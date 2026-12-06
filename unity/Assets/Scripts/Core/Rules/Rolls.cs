using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;

namespace LoveSurvival.Core
{
    public enum RollOutcome
    {
        CritFail = 0,
        Fail = 1,
        Success = 2,
        Crit = 3,
    }

    /// <summary>One line of the roll breakdown shown to the player ("츤데레 +3", "스트레스 -1").</summary>
    public sealed class RollTerm
    {
        /// <summary>String key for display: "stat.sense", "her.personality.tsundere", "item.flowers", "memory.lied_sleep", "roll.stress" …</summary>
        public string Key;
        public int Value;
        public RollTerm() { }
        public RollTerm(string key, int value) { Key = key; Value = value; }
    }

    public sealed class RollResult
    {
        public int Natural;
        public int Modifier;
        public int Total;
        public int Dc;
        public int CritMargin;
        public RollOutcome Outcome;
        public List<RollTerm> Terms = new List<RollTerm>();
    }

    public sealed class RollOdds
    {
        public int Modifier;
        public int Dc;
        public double Success;   // includes crit
        public double Crit;
        public double CritFail;
        public List<RollTerm> Terms = new List<RollTerm>();
    }

    /// <summary>
    /// Judgment: d20 + sense + mods + statMods − stress penalty vs DC.
    /// Natural 20 or total ≥ DC + critMargin → crit. Natural 1 → crit fail regardless of total.
    /// </summary>
    public static class Rolls
    {
        public static List<RollTerm> Terms(ChoiceDef ch, GameData data, GameState s)
        {
            var terms = new List<RollTerm>();
            int sense = s.Stat("sense");
            if (sense != 0) terms.Add(new RollTerm("stat.sense", sense));

            if (ch.Mods != null)
            {
                foreach (var cat in ch.Mods.Properties())
                {
                    var map = cat.Value as JObject;
                    if (map == null) continue;
                    foreach (var p in map.Properties())
                    {
                        int v = (int)Math.Round(JsonUtil.AsDouble(p.Value));
                        if (v == 0) continue;
                        bool hit;
                        string key;
                        switch (cat.Name)
                        {
                            case "items": hit = s.ItemCount(p.Name) > 0; key = "item." + p.Name; break;
                            case "flags": hit = s.Flags.Contains(p.Name); key = "flag." + p.Name; break;
                            case "memory": hit = s.HasMemory(p.Name); key = "memory." + p.Name; break;
                            case "traits": hit = s.Traits.Contains(p.Name); key = "trait." + p.Name; break;
                            case "facts": hit = s.Fact(p.Name) > 0; key = "fact." + p.Name; break;
                            case "impressions": hit = s.Impression(p.Name) > 0; key = "imp." + p.Name; break;
                            default: hit = s.Her != null && s.Her.Has(cat.Name, p.Name); key = "her." + cat.Name + "." + p.Name; break;
                        }
                        if (hit) terms.Add(new RollTerm(key, v));
                    }
                }
            }

            if (ch.StatMods != null)
            {
                foreach (var kv in ch.StatMods)
                {
                    int v = (int)Math.Floor(s.Stat(kv.Key) * kv.Value);
                    if (v != 0) terms.Add(new RollTerm("stat." + kv.Key, v));
                }
            }

            int stress = s.Stat("stress");
            int penalty = 0;
            if (data.Config.StressPenalty != null)
            {
                foreach (var row in data.Config.StressPenalty)
                {
                    if (row != null && row.Length >= 2 && stress >= row[0]) penalty = Math.Max(penalty, row[1]);
                }
            }
            if (penalty != 0) terms.Add(new RollTerm("roll.stress", -penalty));
            return terms;
        }

        public static int Sum(List<RollTerm> terms)
        {
            int m = 0;
            foreach (var t in terms) m += t.Value;
            return m;
        }

        public static int CritMarginFor(ChoiceDef ch, GameData data)
        {
            return ch.CritMargin ?? data.Config.Dice.CritMargin;
        }

        public static RollOutcome Judge(int natural, int modifier, int dc, int critMargin, int sides, bool natCritNeedsDc = false)
        {
            if (natural <= 1) return RollOutcome.CritFail;
            int total = natural + modifier;
            if (total >= dc + critMargin) return RollOutcome.Crit;
            if (natural >= sides) return natCritNeedsDc && total < dc ? RollOutcome.Success : RollOutcome.Crit;
            return total >= dc ? RollOutcome.Success : RollOutcome.Fail;
        }

        public static RollResult Roll(ChoiceDef ch, GameData data, GameState s, IRandom rng)
        {
            var r = new RollResult();
            r.Terms = Terms(ch, data, s);
            r.Modifier = Sum(r.Terms);
            r.Dc = ch.Dc;
            r.CritMargin = CritMarginFor(ch, data);
            int sides = data.Config.Dice.Sides;
            r.Natural = rng.Die(sides);
            r.Total = r.Natural + r.Modifier;
            r.Outcome = Judge(r.Natural, r.Modifier, r.Dc, r.CritMargin, sides, data.Config.Dice.NatCritNeedsDc);
            return r;
        }

        public static RollOdds Odds(ChoiceDef ch, GameData data, GameState s)
        {
            var o = new RollOdds();
            o.Terms = Terms(ch, data, s);
            o.Modifier = Sum(o.Terms);
            o.Dc = ch.Dc;
            int sides = data.Config.Dice.Sides;
            int margin = CritMarginFor(ch, data);
            int succ = 0, crit = 0, cf = 0;
            for (int n = 1; n <= sides; n++)
            {
                var res = Judge(n, o.Modifier, o.Dc, margin, sides, data.Config.Dice.NatCritNeedsDc);
                if (res == RollOutcome.Crit) { crit++; succ++; }
                else if (res == RollOutcome.Success) succ++;
                else if (res == RollOutcome.CritFail) cf++;
            }
            o.Success = (double)succ / sides;
            o.Crit = (double)crit / sides;
            o.CritFail = (double)cf / sides;
            return o;
        }
    }
}
