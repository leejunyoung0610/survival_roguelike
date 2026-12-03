using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;

namespace LoveSurvival.Core
{
    /// <summary>
    /// The single condition evaluator used by triggers, requires, variants, branches and endings.
    ///
    /// Combinators:  {"all":[…]}  {"any":[…]}  {"not":{…}}   (a bare array means all)
    /// Leaves (one type key per object; extra keys are operands):
    ///   {"stat":"stamina","lte":30}            ops: gte gt lte lt eq ne
    ///   {"counter":"action.parttime","gte":1}  same ops
    ///   {"week":[2,4]}                         inclusive range
    ///   {"stage":"some"} / {"stage":["some","dating_early"]}
    ///   {"her":"personality","is":"planner"} / {"her":"contact","in":["caller","batch"]}
    ///   {"flag":"x"}  {"notFlag":"x"}
    ///   {"item":"flowers"} (count ≥ 1, or with ops: {"item":"chocolate","gte":2})
    ///   {"trait":"x"}
    ///   {"routine":"night_call","is":"daily"} / {"routine":"night_call","in":[…]}
    ///   {"lastAction":"drink_with_friend"}   (done this week)
    ///   {"lastPlace":"restaurant"} / {"lastPlace":"any","in":["restaurant","cafe"]}   (place of the latest date)
    ///   {"memory":"said_whatever"}  {"notMemory":"x"}
    ///   {"beatDone":"first_date"}
    ///   {"fact":"said_whatever"} (count ≥ 1, or with ops)   {"impression":"takes_plans_lightly"} (same)
    ///   {"weather":"rain"|"checked"|"umbrella"}  {"weather":"chance","gte":30}
    /// Trigger meta keys (weight, cooldown, chance) are ignored here.
    /// Unknown keys make the condition false (the validator reports them before shipping).
    /// </summary>
    public static class Conditions
    {
        public static readonly string[] LeafKeys =
        {
            "stat", "counter", "week", "stage", "her", "flag", "notFlag", "item", "trait",
            "routine", "lastAction", "lastPlace", "memory", "notMemory", "beatDone", "fact", "impression", "weather"
        };

        public static readonly string[] OpKeys = { "gte", "gt", "lte", "lt", "eq", "ne" };

        static readonly HashSet<string> Meta = new HashSet<string> { "weight", "cooldown", "chance" };

        public static bool Eval(JToken cond, GameState s)
        {
            if (cond == null || cond.Type == JTokenType.Null) return true;

            var arr = cond as JArray;
            if (arr != null)
            {
                foreach (var c in arr) if (!Eval(c, s)) return false;
                return true;
            }

            var o = cond as JObject;
            if (o == null) return JsonUtil.IsTruthy(cond);

            JToken t;
            if (o.TryGetValue("all", out t))
            {
                foreach (var c in (JArray)t) if (!Eval(c, s)) return false;
                return true;
            }
            if (o.TryGetValue("any", out t))
            {
                foreach (var c in (JArray)t) if (Eval(c, s)) return true;
                return false;
            }
            if (o.TryGetValue("not", out t)) return !Eval(t, s);

            foreach (var key in LeafKeys)
            {
                if (o.TryGetValue(key, out t)) return Leaf(key, t, o, s);
            }

            // Only meta keys (or empty) → no condition.
            foreach (var p in o.Properties()) if (!Meta.Contains(p.Name)) return false;
            return true;
        }

        static bool Leaf(string key, JToken v, JObject o, GameState s)
        {
            switch (key)
            {
                case "stat":
                    return Compare(s.Stat(v.ToString()), o, true);
                case "counter":
                    return Compare(s.Counter(v.ToString()), o, true);
                case "week":
                {
                    var r = v as JArray;
                    if (r == null) return s.Week == v.Value<int>();
                    int from = r[0].Value<int>(), to = r.Count > 1 ? r[1].Value<int>() : from;
                    return s.Week >= from && s.Week <= to;
                }
                case "stage":
                    return JsonUtil.AsStrings(v).Contains(s.Stage);
                case "her":
                {
                    if (s.Her == null) return false;
                    string cat = v.ToString();
                    JToken isTok;
                    if (o.TryGetValue("is", out isTok)) return s.Her.Has(cat, isTok.ToString());
                    JToken inTok;
                    if (o.TryGetValue("in", out inTok))
                    {
                        foreach (var id in JsonUtil.AsStrings(inTok)) if (s.Her.Has(cat, id)) return true;
                        return false;
                    }
                    return false;
                }
                case "flag":
                    return s.Flags.Contains(v.ToString());
                case "notFlag":
                    return !s.Flags.Contains(v.ToString());
                case "item":
                    return HasOp(o) ? Compare(s.ItemCount(v.ToString()), o, false) : s.ItemCount(v.ToString()) > 0;
                case "trait":
                    return s.Traits.Contains(v.ToString());
                case "routine":
                {
                    string current;
                    if (!s.Routines.TryGetValue(v.ToString(), out current)) return false;
                    JToken isTok;
                    if (o.TryGetValue("is", out isTok)) return current == isTok.ToString();
                    JToken inTok;
                    if (o.TryGetValue("in", out inTok)) return JsonUtil.AsStrings(inTok).Contains(current);
                    return false;
                }
                case "lastAction":
                    return s.ActionsThisWeek.Contains(v.ToString());
                case "lastPlace":
                {
                    if (string.IsNullOrEmpty(s.LastPlace)) return false;
                    JToken inTok;
                    if (o.TryGetValue("in", out inTok)) return JsonUtil.AsStrings(inTok).Contains(s.LastPlace);
                    return v.ToString() == "any" || s.LastPlace == v.ToString();
                }
                case "memory":
                    return s.HasMemory(v.ToString());
                case "notMemory":
                    return !s.HasMemory(v.ToString());
                case "beatDone":
                    return s.BeatsDone.Contains(v.ToString());
                case "fact":
                    return HasOp(o) ? Compare(s.Fact(v.ToString()), o, false) : s.Fact(v.ToString()) > 0;
                case "impression":
                    return HasOp(o) ? Compare(s.Impression(v.ToString()), o, false) : s.Impression(v.ToString()) > 0;
                case "weather":
                    switch (v.ToString())
                    {
                        case "rain": return s.Rain;
                        case "checked": return s.ForecastChecked;
                        case "umbrella": return s.Umbrella;
                        case "chance": return Compare(s.RainChance, o, true);
                    }
                    return false;
            }
            return false;
        }

        static bool HasOp(JObject o)
        {
            foreach (var op in OpKeys) if (o[op] != null) return true;
            return false;
        }

        static bool Compare(int value, JObject o, bool requireOp)
        {
            bool any = false;
            foreach (var op in OpKeys)
            {
                var t = o[op];
                if (t == null) continue;
                any = true;
                double x = JsonUtil.AsDouble(t);
                bool ok;
                switch (op)
                {
                    case "gte": ok = value >= x; break;
                    case "gt": ok = value > x; break;
                    case "lte": ok = value <= x; break;
                    case "lt": ok = value < x; break;
                    case "eq": ok = Math.Abs(value - x) < 1e-9; break;
                    default: ok = Math.Abs(value - x) > 1e-9; break;
                }
                if (!ok) return false;
            }
            return any || !requireOp;
        }
    }
}
