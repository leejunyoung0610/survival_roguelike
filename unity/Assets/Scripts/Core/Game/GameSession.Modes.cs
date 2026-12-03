using System.Collections.Generic;
using Newtonsoft.Json.Linq;

namespace LoveSurvival.Core
{
    /// <summary>One perspective and how likely it is, from some observer's point of view.</summary>
    public sealed class ModeBelief
    {
        public ModeDef Mode;
        public double P;
    }

    /// <summary>
    /// Perspective cards (기획서 0-3): when a card opens, the day's perspective is drawn from
    /// base weight × her profile × my past (facts, impressions) and saved, so a reload continues the same scene.
    /// The player never sees the draw. Previews and the simulator can ask what a player could have guessed.
    /// </summary>
    public sealed partial class GameSession
    {
        /// <summary>Weight of each perspective right now (0 when not eligible). Exposed for the simulator's reports.</summary>
        public double ModeWeight(ModeDef m)
        {
            return ModeWeight(m, true);
        }

        /// <summary>
        /// knowsHidden = false: modifiers that test a hidden trait of hers (기획서 2-4: love, mine, sensitive, asks, repair)
        /// count as ×1, because a player cannot know them yet. Visible traits and my own history still count.
        /// </summary>
        public double ModeWeight(ModeDef m, bool knowsHidden)
        {
            if (m == null || !Conditions.Eval(m.Requires, State)) return 0;
            double w = m.Weight;
            if (m.Mods != null)
            {
                foreach (var mod in m.Mods)
                {
                    if (!knowsHidden && TouchesHidden(mod.If)) continue;
                    if (Conditions.Eval(mod.If, State)) w *= mod.X;
                }
            }
            return w > 0 ? w : 0;
        }

        /// <summary>
        /// Normalized perspective probabilities. face != null keeps only perspectives showing that expression
        /// (the cue the view draws when the card opens). Empty when nothing is eligible.
        /// </summary>
        public List<ModeBelief> ModeBeliefs(CardDef c, bool knowsHidden, string face)
        {
            var list = new List<ModeBelief>();
            if (c == null || c.Modes == null) return list;
            double sum = 0;
            foreach (var m in c.Modes)
            {
                if (face != null && m.Face != face) continue;
                double w = ModeWeight(m, knowsHidden);
                if (w <= 0) continue;
                list.Add(new ModeBelief { Mode = m, P = w });
                sum += w;
            }
            if (sum <= 0) return new List<ModeBelief>();
            foreach (var b in list) b.P /= sum;
            return list;
        }

        /// <summary>The face cue of the card on screen (public: the view shows it), or null.</summary>
        public string CurrentFace
        {
            get
            {
                var inst = State != null ? State.Current : null;
                if (inst == null || inst.Mode == null) return null;
                var m = FindMode(Data.CardMap[inst.CardId], inst.Mode);
                return m != null ? m.Face : null;
            }
        }

        public static ModeDef FindMode(CardDef c, string id)
        {
            if (c == null || c.Modes == null) return null;
            foreach (var m in c.Modes) if (m.Id == id) return m;
            return null;
        }

        /// <summary>
        /// What a choice would get under a perspective right now, judged the way Choose judges it: the choice's own
        /// facts and impressions are counted first ("또 아무거나예요?" sees this time too). Does not change the state.
        /// </summary>
        public JObject ModeOutcomeFor(ChoiceDef ch, string mode)
        {
            BumpChoiceRecords(ch, +1);
            try { return ResolveModeOutcome(ch, mode); }
            finally { BumpChoiceRecords(ch, -1); }
        }

        void BumpChoiceRecords(ChoiceDef ch, int sign)
        {
            if (ch == null || ch.Effects == null) return;
            JToken v;
            if (ch.Effects.TryGetValue("fact", out v))
                foreach (var f in JsonUtil.AsStrings(v)) State.Counters["fact." + f] = State.Fact(f) + sign;
            if (ch.Effects.TryGetValue("impression", out v))
                foreach (var f in JsonUtil.AsStrings(v)) State.Counters["imp." + f] = State.Impression(f) + sign;
        }

        bool TouchesHidden(JToken cond)
        {
            if (cond == null) return false;
            var o = cond as JObject;
            if (o != null)
            {
                JToken cat;
                if (o.TryGetValue("her", out cat) && cat.Type == JTokenType.String && Data.HerGen.Hidden.Contains((string)cat)) return true;
                foreach (var p in o.Properties()) if (TouchesHidden(p.Value)) return true;
                return false;
            }
            var a = cond as JArray;
            if (a != null) foreach (var x in a) if (TouchesHidden(x)) return true;
            return false;
        }

        /// <summary>Draws the day's perspective: base weight × her profile × my past (facts, impressions).</summary>
        ModeDef PickMode(CardDef c)
        {
            var weights = new List<double>(c.Modes.Count);
            foreach (var m in c.Modes) weights.Add(ModeWeight(m));
            int i = Rng.WeightedIndex(weights);
            if (i < 0)
            {
                Warn("card '" + c.Id + "' has no eligible perspective");
                return null;
            }
            return c.Modes[i];
        }

        /// <summary>The perspective outcome for a choice: an effects object, or the first matching {if, then}.</summary>
        JObject ResolveModeOutcome(ChoiceDef ch, string mode)
        {
            JToken t;
            if (ch.ByMode == null || mode == null || !ch.ByMode.TryGetValue(mode, out t) || t == null) return null;
            var o = t as JObject;
            if (o != null) return o;
            var arr = t as JArray;
            if (arr == null) return null;
            foreach (var b in arr)
            {
                var bo = b as JObject;
                if (bo == null) continue;
                if (bo["if"] == null || Conditions.Eval(bo["if"], State)) return bo["then"] as JObject ?? new JObject();
            }
            return new JObject();
        }
    }
}
