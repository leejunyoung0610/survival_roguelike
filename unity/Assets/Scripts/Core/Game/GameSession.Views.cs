using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;

namespace LoveSurvival.Core
{
    public sealed class ChoiceView
    {
        public int Index;
        public string Label;
        public string Type;
        /// <summary>Only for type "roll".</summary>
        public RollOdds Odds;
    }

    /// <summary>Expected outcome of a choice — used by AI policies in the simulator and optional UI hints.</summary>
    public sealed class ChoicePreview
    {
        public readonly Dictionary<string, double> ExpectedStats = new Dictionary<string, double>();
        public readonly Dictionary<string, double> EndingChance = new Dictionary<string, double>();
        /// <summary>Perspective cards: chance of each result tier (worse / mend / turn / plain) as the previewer sees it.</summary>
        public readonly Dictionary<string, double> TierChance = new Dictionary<string, double>();
        public double SuccessChance = 1.0;

        public double Stat(string id)
        {
            double v;
            return ExpectedStats.TryGetValue(id, out v) ? v : 0;
        }
    }

    public sealed partial class GameSession
    {
        /// <summary>Assumed minigame success rate for previews (the view's real score decides in play).</summary>
        public double PreviewMinigameSuccess = 0.6;

        /// <summary>
        /// When false (default) previews ignore her hidden traits (love language, mine) — the information a player has.
        /// Set true only for debugging/oracle analysis.
        /// </summary>
        public bool PreviewKnowsHidden = false;
        /// <summary>Perspective cards: whether previews narrow the perspectives by the face cue on screen.</summary>
        public bool PreviewSeesFace = false;

        // ------------------------------------------------------------ text

        public string Text(string key, params object[] args)
        {
            return Data.Strings.Format(key, ResolveToken, args);
        }

        public string ResolveToken(string name)
        {
            var her = State != null ? State.Her : null;
            switch (name)
            {
                case "her":
                    return her != null ? her.Name : null;
                case "herFood":
                    return her != null && her.LikedFoods.Count > 0 ? Data.Strings.Raw("food." + her.LikedFoods[0]) : null;
                case "herPlace":
                    return her != null && her.LikedPlaces.Count > 0 ? PlaceName(her.LikedPlaces[0]) : null;
                case "observed":
                    return State != null && State.Current != null && State.Current.ObservedPart != null
                        ? Data.Strings.Raw("observe." + State.Current.ObservedPart) : null;
                case "place":
                    return State != null && State.LastPlace != null ? PlaceName(State.LastPlace) : null;
                case "rainChance":
                    return State != null ? State.RainChance.ToString(System.Globalization.CultureInfo.InvariantCulture) : null;
            }
            return null;
        }

        public string PlaceName(string placeId)
        {
            PlaceDef p;
            return Data.Places.TryGetValue(placeId, out p) ? Data.Strings.Raw(p.Name) : placeId;
        }

        public List<ChoiceView> CurrentChoices()
        {
            var list = new List<ChoiceView>();
            var inst = State != null ? State.Current : null;
            if (inst == null) return list;
            var card = Data.CardMap[inst.CardId];
            foreach (int i in inst.Visible)
            {
                var ch = card.Choices[i];
                var v = new ChoiceView { Index = i, Label = Text(ch.Label), Type = ch.Type ?? "safe" };
                if (v.Type == "roll") v.Odds = Rolls.Odds(ch, Data, State);
                list.Add(v);
            }
            return list;
        }

        public string CurrentCardText()
        {
            var inst = State != null ? State.Current : null;
            if (inst == null) return null;
            string t = Text(inst.TextKey);
            if (inst.ObserveHint && inst.ObservedPart != null && Data.Strings.Has("card.observe.hint"))
                t += "\n" + Text("card.observe.hint");
            return t;
        }

        public string SpeakerName(string speaker)
        {
            return Text("speaker." + (speaker ?? "her"));
        }

        // ------------------------------------------------------------ previews (no side effects, no RNG)

        sealed class Branch
        {
            public double P;
            public JObject Fx;
            public CritMode Mode;
            public Branch(double p, JObject fx, CritMode mode) { P = p; Fx = fx; Mode = mode; }
        }

        public ChoicePreview Preview(int choiceIndex)
        {
            var inst = State.Current;
            var card = Data.CardMap[inst.CardId];
            var ch = card.Choices[choiceIndex];
            var opts = ApplyOpts.ForChoice(ch, card.Id);
            var pv = new ChoicePreview();
            var branches = new List<Branch>();
            string type = ch.Type ?? "safe";

            // Perspective cards: the draw is hidden, so the preview averages over what the previewer could guess.
            if (inst.Mode != null && ch.ByMode != null && ch.ByMode.ContainsKey(inst.Mode))
            {
                Accumulate(pv, 1, ch.Effects, opts);
                foreach (var b in ModeBeliefs(card, PreviewKnowsHidden, PreviewSeesFace ? CurrentFace : null))
                {
                    var fx = ModeOutcomeFor(ch, b.Mode.Id);
                    string tier = fx != null && fx["tier"] != null ? (string)fx["tier"] : "plain";
                    Add(pv.TierChance, tier, b.P);
                    Accumulate(pv, b.P, WithAffectionBy(fx, ch), opts);
                }
                return pv;
            }

            switch (type)
            {
                case "safe":
                    branches.Add(new Branch(1, WithAffectionBy(ch.Effects, ch), CritMode.None));
                    break;
                case "roll":
                {
                    var o = Rolls.Odds(ch, Data, State);
                    pv.SuccessChance = o.Success;
                    double succ = o.Success - o.Crit, fail = 1 - o.Success - o.CritFail;
                    if (o.Crit > 0) branches.Add(ch.OnCrit != null ? new Branch(o.Crit, WithAffectionBy(ch.OnCrit, ch), CritMode.None)
                                                                  : new Branch(o.Crit, WithAffectionBy(ch.OnSuccess, ch), CritMode.Crit));
                    if (succ > 0) branches.Add(new Branch(succ, WithAffectionBy(ch.OnSuccess, ch), CritMode.None));
                    if (fail > 0) branches.Add(new Branch(fail, WithAffectionBy(ch.OnFail, ch), CritMode.None));
                    if (o.CritFail > 0) branches.Add(ch.OnCritFail != null ? new Branch(o.CritFail, WithAffectionBy(ch.OnCritFail, ch), CritMode.None)
                                                                          : new Branch(o.CritFail, WithAffectionBy(ch.OnFail, ch), CritMode.CritFail));
                    break;
                }
                case "observe":
                {
                    int parts = card.Observe != null && card.Observe.Parts != null ? card.Observe.Parts.Count : Math.Max(1, Data.HerGen.ObserveParts.Count);
                    double p = inst.ObserveHint ? (ch.Answer == inst.ObservedPart ? 1.0 : 0.0) : 1.0 / Math.Max(1, parts);
                    pv.SuccessChance = p;
                    var ok = ch.OnSuccess ?? (card.Observe != null ? card.Observe.OnCorrect : null);
                    var bad = ch.OnFail ?? (card.Observe != null ? card.Observe.OnWrong : null);
                    if (p > 0) branches.Add(new Branch(p, WithAffectionBy(ok, ch), CritMode.None));
                    if (p < 1) branches.Add(new Branch(1 - p, WithAffectionBy(bad, ch), CritMode.None));
                    break;
                }
                case "branch":
                {
                    JObject fx = null;
                    if (ch.Branches != null)
                        foreach (var b in ch.Branches) if (b.If == null || Conditions.Eval(b.If, State)) { fx = b.Effects; break; }
                    branches.Add(new Branch(1, WithAffectionBy(fx, ch), CritMode.None));
                    break;
                }
                case "minigame":
                {
                    double p = PreviewMinigameSuccess;
                    pv.SuccessChance = p;
                    if (ch.Minigame != null)
                    {
                        branches.Add(new Branch(p, WithAffectionBy(ch.Minigame.OnSuccess, ch), CritMode.None));
                        branches.Add(new Branch(1 - p, WithAffectionBy(ch.Minigame.OnFail, ch), CritMode.None));
                    }
                    break;
                }
            }

            if (type != "safe") Accumulate(pv, 1, ch.Effects, opts);
            foreach (var b in branches) Accumulate(pv, b.P, b.Fx, opts.With(b.Mode));
            return pv;
        }

        void Accumulate(ChoicePreview pv, double p, JObject fx, ApplyOpts o)
        {
            if (fx == null || p <= 0) return;
            foreach (var prop in fx.Properties())
            {
                if (Data.IsStat(prop.Name))
                {
                    double d = PreviewStatDelta(prop.Name, JsonUtil.AsDouble(prop.Value), o, false, PreviewKnowsHidden);
                    Add(pv.ExpectedStats, prop.Name, p * d);
                }
                else if (prop.Name == "date")
                {
                    string id = ResolvePlace(prop.Value.ToString());
                    PlaceDef place;
                    if (id != null && Data.Places.TryGetValue(id, out place))
                    {
                        var dateOpts = new ApplyOpts { ScaleAffection = true, Love = "time" };
                        Add(pv.ExpectedStats, "affection", p * PreviewStatDelta("affection", place.Affection, dateOpts, false, PreviewKnowsHidden));
                        Add(pv.ExpectedStats, "money", -p * DateCost(id));
                        Add(pv.ExpectedStats, "stamina", p * place.Stamina);
                        if (place.Effects != null)
                            foreach (var pe in place.Effects.Properties())
                                if (Data.IsStat(pe.Name)) Add(pv.ExpectedStats, pe.Name, p * JsonUtil.AsDouble(pe.Value));
                    }
                }
                else if (prop.Name == "ending")
                {
                    Add(pv.EndingChance, prop.Value.ToString(), p);
                }
                else if (prop.Name == "endingCheck")
                {
                    Add(pv.EndingChance, "final", p);
                }
            }
        }

        static void Add(Dictionary<string, double> d, string k, double v)
        {
            double cur;
            d.TryGetValue(k, out cur);
            d[k] = cur + v;
        }
    }
}
