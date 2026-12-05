using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;

namespace LoveSurvival.Core
{
    public sealed partial class GameSession
    {
        public CardDef CurrentCard
        {
            get
            {
                if (State == null || State.Current == null) return null;
                CardDef c;
                return Data.CardMap.TryGetValue(State.Current.CardId, out c) ? c : null;
            }
        }

        void AdvanceCards()
        {
            if (State.Phase != Phase.Cards) return;
            var next = Director.Next(this);
            if (next == null)
            {
                if (State.Scenario != null) EndScenario();
                else EndWeek();
                return;
            }
            ShowCard(next);
        }

        void ShowCard(CardDef c)
        {
            var s = State;
            var inst = new CardInstance { CardId = c.Id, TextKey = c.Text };

            if (c.Variants != null)
            {
                foreach (var v in c.Variants)
                {
                    if (Conditions.Eval(v.If, s)) { inst.TextKey = v.Text; break; }
                }
            }

            if (c.Observe != null)
            {
                var parts = c.Observe.Parts != null && c.Observe.Parts.Count > 0 ? c.Observe.Parts : Data.HerGen.ObserveParts;
                if (parts.Count > 0) inst.ObservedPart = Rng.Pick(parts);
                inst.ObserveHint = s.Stat("sense") >= Data.Config.ObserveSenseHint;
            }

            BeatDef beat;
            bool isBeat = Director.IsBeatCard(this, c.Id, out beat);
            if (isBeat) s.BeatsDone.Add(beat.Id);

            inst.UsedSlot = s.CardSlotsLeft > 0;
            if (inst.UsedSlot) s.CardSlotsLeft--;
            s.CardsThisWeek++;

            s.CardLastWeek[c.Id] = s.Week;
            s.CardHistory.Add(c.Id);
            s.CategoryHistory.Add(c.Category ?? "");
            s.SpeakerLastWeek[c.Speaker ?? "her"] = s.Week;

            var t = Data.Config.Tension;
            if (c.Tone == "negative") s.Tension = Clamp(s.Tension + t.Negative, 0, 100);
            else if (c.Tone == "positive") s.Tension = Clamp(s.Tension + t.Positive, 0, 100);

            ModeDef mode = null;
            if (c.Modes != null && c.Modes.Count > 0)
            {
                mode = PickMode(c);
                inst.Mode = mode != null ? mode.Id : null;
            }

            s.Current = inst;
            Emit(new GameEvent
            {
                Type = GameEventType.CardShown, Id = c.Id, TextKey = inst.TextKey, Extra = inst.ObservedPart,
                Mode = inst.Mode, Face = mode != null ? mode.Face : null,
            });
            ApplyEffects(c.OnShow, ApplyOpts.Plain("onShow:" + c.Id));

            // Visibility is decided once, after onShow, so the list cannot change under the player's finger.
            for (int i = 0; i < c.Choices.Count; i++)
            {
                if (Conditions.Eval(c.Choices[i].Requires, s)) inst.Visible.Add(i);
            }
            if (inst.Visible.Count == 0)
            {
                Warn("card '" + c.Id + "' has no visible choice; showing all");
                for (int i = 0; i < c.Choices.Count; i++) inst.Visible.Add(i);
            }
        }

        /// <summary>Choose by index into CardDef.Choices (must be in State.Current.Visible).</summary>
        public void Choose(int choiceIndex)
        {
            RequirePhase(Phase.Cards);
            RequireNoMinigame();
            var inst = State.Current;
            if (inst == null) throw new InvalidOperationException("no card");
            if (!inst.Visible.Contains(choiceIndex)) throw new ArgumentException("choice " + choiceIndex + " is not available");

            var card = Data.CardMap[inst.CardId];
            var ch = card.Choices[choiceIndex];
            inst.ChosenIndex = choiceIndex;
            _pendingEnding = null;
            _pendingFinalCheck = false;

            var opts = ApplyOpts.ForChoice(ch, card.Id);
            string type = string.IsNullOrEmpty(ch.Type) ? "safe" : ch.Type;
            Emit(new GameEvent { Type = GameEventType.ChoiceMade, Id = card.Id, New = choiceIndex, Extra = type });

            // Perspective cards: world effects first, then the outcome for today's perspective.
            if (inst.Mode != null && ch.ByMode != null && ch.ByMode.ContainsKey(inst.Mode))
            {
                ApplyEffects(ch.Effects, opts);
                var outcome = ResolveModeOutcome(ch, inst.Mode);
                string tier = outcome != null ? (string)outcome["tier"] : null;
                Emit(new GameEvent { Type = GameEventType.Outcome, Id = card.Id, New = choiceIndex, Mode = inst.Mode, Extra = tier ?? "plain" });
                if (tier == "worse" && card.Topics != null)
                {
                    foreach (var topic in card.Topics) State.TopicCooldownUntil[topic] = State.Week + Data.Config.Director.TopicCooldownWeeks;
                }
                FinishChoice(ch, WithAffectionBy(outcome, ch), opts);
                return;
            }

            if (type != "safe") ApplyEffects(ch.Effects, opts);

            switch (type)
            {
                case "safe":
                    FinishChoice(ch, WithAffectionBy(ch.Effects, ch), opts);
                    break;

                case "roll":
                {
                    var r = Rolls.Roll(ch, Data, State, Rng);
                    Emit(new GameEvent { Type = GameEventType.Roll, Id = card.Id, Roll = r });
                    JObject outcome;
                    CritMode mode = CritMode.None;
                    switch (r.Outcome)
                    {
                        case RollOutcome.Crit:
                            if (ch.OnCrit != null) outcome = ch.OnCrit;
                            else { outcome = ch.OnSuccess; mode = CritMode.Crit; }
                            break;
                        case RollOutcome.Success:
                            outcome = ch.OnSuccess;
                            break;
                        case RollOutcome.CritFail:
                            if (ch.OnCritFail != null) outcome = ch.OnCritFail;
                            else { outcome = ch.OnFail; mode = CritMode.CritFail; }
                            break;
                        default:
                            outcome = ch.OnFail;
                            break;
                    }
                    FinishChoice(ch, WithAffectionBy(outcome, ch), opts.With(mode));
                    break;
                }

                case "observe":
                {
                    bool correct = ch.Answer != null && ch.Answer == inst.ObservedPart;
                    JObject outcome = correct
                        ? (ch.OnSuccess ?? (card.Observe != null ? card.Observe.OnCorrect : null))
                        : (ch.OnFail ?? (card.Observe != null ? card.Observe.OnWrong : null));
                    FinishChoice(ch, WithAffectionBy(outcome, ch), opts);
                    break;
                }

                case "branch":
                {
                    JObject outcome = null;
                    if (ch.Branches != null)
                    {
                        foreach (var b in ch.Branches)
                        {
                            if (b.If == null || Conditions.Eval(b.If, State)) { outcome = b.Effects; break; }
                        }
                    }
                    FinishChoice(ch, WithAffectionBy(outcome, ch), opts);
                    break;
                }

                case "minigame":
                    if (ch.Minigame == null)
                    {
                        Warn("minigame choice without spec in " + card.Id);
                        FinishChoice(ch, WithAffectionBy(ch.OnSuccess, ch), opts);
                        break;
                    }
                    State.Pending = new PendingMinigame { Source = "card", CardId = card.Id, ChoiceIndex = choiceIndex };
                    Emit(new GameEvent { Type = GameEventType.MinigameRequested, Id = ch.Minigame.Kind, Extra = card.Id });
                    break;

                default:
                    Warn("unknown choice type '" + type + "' in " + card.Id);
                    FinishChoice(ch, WithAffectionBy(ch.Effects, ch), opts);
                    break;
            }
        }

        /// <summary>The spec of the minigame the view must play now (null when none).</summary>
        public MinigameDef PendingMinigameSpec
        {
            get
            {
                var p = State != null ? State.Pending : null;
                if (p == null) return null;
                if (p.Source == "card")
                {
                    CardDef c;
                    return Data.CardMap.TryGetValue(p.CardId, out c) ? c.Choices[p.ChoiceIndex].Minigame : null;
                }
                ActionDef a;
                if (!Data.Actions.TryGetValue(p.ActionId, out a)) return null;
                var opt = FindOption(a, p.OptionId);
                return opt != null && opt.Minigame != null ? opt.Minigame : a.Minigame;
            }
        }

        /// <summary>Report the minigame score in [0, 1].</summary>
        public void SubmitMinigame(double score)
        {
            var p = State.Pending;
            if (p == null) throw new InvalidOperationException("no minigame pending");
            var spec = PendingMinigameSpec;
            State.Pending = null;
            score = Math.Max(0, Math.Min(1, score));
            bool ok = score >= spec.Threshold;
            Emit(new GameEvent { Type = GameEventType.MinigameResult, Id = spec.Kind, Score = score, Extra = ok ? "ok" : "fail" });

            if (p.Source == "card")
            {
                var card = Data.CardMap[p.CardId];
                var ch = card.Choices[p.ChoiceIndex];
                var opts = ApplyOpts.ForChoice(ch, card.Id);
                ApplyScale(spec, score, opts);
                FinishChoice(ch, WithAffectionBy(ok ? spec.OnSuccess : spec.OnFail, ch), opts);
            }
            else
            {
                var opts = new ApplyOpts { ScaleAffection = true, Source = "action:" + p.ActionId };
                ApplyScale(spec, score, opts);
                ApplyEffects(ok ? spec.OnSuccess : spec.OnFail, opts);
                AfterAction();
            }
        }

        void ApplyScale(MinigameDef spec, double score, ApplyOpts opts)
        {
            if (spec.Scale == null) return;
            foreach (var kv in spec.Scale)
            {
                if (kv.Value == null || kv.Value.Length < 2) continue;
                double v = kv.Value[0] + (kv.Value[1] - kv.Value[0]) * score;
                ApplyStatDelta(kv.Key, v, opts);
            }
        }

        /// <summary>Clone of the outcome with affectionBy folded into its affection value.</summary>
        JObject WithAffectionBy(JObject outcome, ChoiceDef ch)
        {
            int bonus = HerBonus(ch.AffectionBy);
            if (bonus == 0) return outcome;
            var o = outcome != null ? (JObject)outcome.DeepClone() : new JObject();
            o["affection"] = JsonUtil.AsDouble(o["affection"]) + bonus;
            return o;
        }

        void FinishChoice(ChoiceDef ch, JObject outcome, ApplyOpts opts)
        {
            ApplyEffects(outcome, opts);
            bool hasReply = outcome != null && outcome["reply"] != null;
            if (!hasReply && !string.IsNullOrEmpty(ch.Reply)) EmitReply(ch.Reply);
            CompleteCard();
        }

        void CompleteCard()
        {
            State.Current = null;
            if (State.Scenario != null)
            {
                // A test scene judges no ending: only follow-ups scheduled for this week still play.
                AdvanceCards();
                return;
            }
            if (ResolvePendingEnding()) return;
            if (CheckInstantEndings()) return;
            AdvanceCards();
        }
    }
}
