using System.Collections.Generic;

namespace LoveSurvival.Core
{
    /// <summary>Plug-in point for new card sources (story arcs, calendar events, season packs).</summary>
    public interface ICardSource
    {
        /// <summary>Return a card to show next, or null. Called only when a card slot is free.</summary>
        CardDef TryNext(GameSession session);
    }

    /// <summary>
    /// Picks the next card. Order:
    ///  1. scheduled chain cards that are due (always shown, even past the weekly slot count)
    ///  2. required beats at the end of their window (forced)
    ///  3. a "last"-position beat when only one slot remains
    ///  4. optional early beats (one chance roll per beat per week)
    ///  4b. setback quota: a negative-tone card when the week has had fewer than config.director.minNegativePerWeek
    ///  5. extra sources (arcs etc. — empty in the slice)
    ///  6. weighted pool, biased by tension
    ///  7. a "last"-position beat if the pool ran dry
    /// Pool rules: once per run unless repeatable, cooldown for repeatables, no more than N of one category in a row,
    /// side characters spaced by config.director.sideSpacingWeeks per speaker.
    /// </summary>
    public sealed class CardDirector
    {
        public readonly List<ICardSource> ExtraSources = new List<ICardSource>();

        public CardDef Next(GameSession session)
        {
            var s = session.State;
            var d = session.Data;

            // 1. scheduled
            for (int i = 0; i < s.Scheduled.Count; i++)
            {
                var sc = s.Scheduled[i];
                if (sc.DueWeek > s.Week) continue;
                s.Scheduled.RemoveAt(i);
                i--;
                CardDef c;
                if (!d.CardMap.TryGetValue(sc.CardId, out c)) continue;
                if (IsEligible(c, session, false)) return c;
            }

            // A designated test scene plays its card and the follow-ups it schedules for this week — nothing else.
            if (s.Scenario != null) return null;

            // 2. forced beats (window ends this week)
            CardDef lastForced = null;
            foreach (var b in d.Beats)
            {
                if (!BeatOpen(b, session)) continue;
                if (b.Weeks[1] != s.Week || !b.Required) continue;
                var c = d.CardMap[b.Card];
                if (!IsEligible(c, session, false)) continue;
                if (b.Position == "last")
                {
                    if (lastForced == null) lastForced = c;
                    continue;
                }
                return c;
            }

            // 3. last-position beat when this is the final slot
            if (lastForced != null && s.CardSlotsLeft <= 1) return lastForced;
            if (s.CardSlotsLeft <= 0) return null;

            // 4. optional early beats
            foreach (var b in d.Beats)
            {
                if (!BeatOpen(b, session)) continue;
                if (b.Weeks[1] == s.Week || b.Position == "last") continue;
                bool passed;
                if (!s.BeatRollsThisWeek.TryGetValue(b.Id, out passed))
                {
                    passed = session.Rng.Chance(d.Config.Director.EarlyBeatChance);
                    s.BeatRollsThisWeek[b.Id] = passed;
                }
                if (!passed) continue;
                var c = d.CardMap[b.Card];
                if (IsEligible(c, session, false)) return c;
            }

            // 4b. setback quota (억까): a negative card this week if none has come yet
            var setback = DrawSetback(session);
            if (setback != null) return setback;

            // 5. extra sources
            foreach (var src in ExtraSources)
            {
                var c = src.TryNext(session);
                if (c != null) return c;
            }

            // 6. weighted pool
            var pick = DrawWeighted(session);
            if (pick != null) return pick;

            // 7. last-position beat with slots to spare but nothing else to show
            return lastForced;
        }

        public bool IsBeatCard(GameSession session, string cardId, out BeatDef beat)
        {
            foreach (var b in session.Data.Beats)
            {
                if (b.Card == cardId) { beat = b; return true; }
            }
            beat = null;
            return false;
        }

        static bool BeatOpen(BeatDef b, GameSession session)
        {
            var s = session.State;
            if (s.BeatsDone.Contains(b.Id)) return false;
            if (!string.IsNullOrEmpty(b.DoneFlag) && s.Flags.Contains(b.DoneFlag)) return false;
            return s.Week >= b.Weeks[0] && s.Week <= b.Weeks[1];
        }

        CardDef DrawSetback(GameSession session)
        {
            var d = session.Data;
            var s = session.State;
            var cfg = d.Config.Director;
            if (cfg.MinNegativePerWeek <= 0 || s.Week < cfg.NegativeFromWeek) return null;
            int shown = 0;
            foreach (var kv in s.CardLastWeek)
            {
                CardDef c;
                if (kv.Value == s.Week && d.CardMap.TryGetValue(kv.Key, out c) && c.Tone == "negative") shown++;
            }
            if (shown >= cfg.MinNegativePerWeek) return null;
            return DrawWeighted(session, c => c.Tone == "negative");
        }

        CardDef DrawWeighted(GameSession session, System.Func<CardDef, bool> only = null)
        {
            var d = session.Data;
            var s = session.State;
            var t = d.Config.Tension;
            var candidates = new List<CardDef>();
            var weights = new List<double>();
            foreach (var c in d.Cards)
            {
                if (only != null && !only(c)) continue;
                if (!IsEligible(c, session, true)) continue;
                double w = c.Weight;
                if (s.Tension >= t.High && c.Tone == "positive") w *= t.HighPositiveWeight;
                if (s.Tension <= t.Low && c.Tone == "negative") w *= t.LowNegativeWeight;
                if (c.Topics != null)
                {
                    foreach (var topic in c.Topics)
                    {
                        int until;
                        if (s.TopicCooldownUntil.TryGetValue(topic, out until) && s.Week <= until)
                        {
                            w *= d.Config.Director.TopicCooldownFactor;
                            break;
                        }
                    }
                }
                if (w <= 0) continue;
                candidates.Add(c);
                weights.Add(w);
            }
            if (candidates.Count == 0) return null;
            int i = session.Rng.WeightedIndex(weights);
            return i < 0 ? null : candidates[i];
        }

        /// <summary>Eligibility shared by every source. Pool-only rules apply when fromPool is true.</summary>
        public bool IsEligible(CardDef c, GameSession session, bool fromPool)
        {
            var s = session.State;
            var d = session.Data;
            if (c.Stage != null && c.Stage.Count > 0 && !c.Stage.Contains(s.Stage)) return false;

            int last;
            bool seen = s.CardLastWeek.TryGetValue(c.Id, out last);
            if (seen)
            {
                if (!c.Repeatable) return false;
                if (c.Cooldown > 0 && s.Week - last < c.Cooldown) return false;
            }

            if (!Conditions.Eval(c.Trigger, s)) return false;

            if (!fromPool) return true;
            if (!c.Pool) return false;

            int maxRow = d.Config.Director.MaxSameCategoryInRow;
            if (maxRow > 0 && s.CategoryHistory.Count >= maxRow)
            {
                bool allSame = true;
                for (int i = s.CategoryHistory.Count - maxRow; i < s.CategoryHistory.Count; i++)
                {
                    if (s.CategoryHistory[i] != c.Category) { allSame = false; break; }
                }
                if (allSame) return false;
            }

            if (!d.Config.Director.NonSideSpeakers.Contains(c.Speaker))
            {
                int lw;
                if (s.SpeakerLastWeek.TryGetValue(c.Speaker, out lw) && s.Week - lw < d.Config.Director.SideSpacingWeeks) return false;
            }

            if (c.Chance < 1.0 && !session.Rng.Chance(c.Chance)) return false;
            return true;
        }
    }
}
