using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;

namespace LoveSurvival.Core
{
    public enum CritMode { None, Crit, CritFail }

    /// <summary>How a block of effects is applied.</summary>
    public sealed class ApplyOpts
    {
        /// <summary>Multiply affection by the stage multiplier (cards and actions; not weekly upkeep).</summary>
        public bool ScaleAffection;
        public string Love;
        public string Mine;
        public CritMode Crit;
        public string Source;

        public static ApplyOpts Plain(string source)
        {
            return new ApplyOpts { Source = source };
        }

        public static ApplyOpts ForChoice(ChoiceDef ch, string cardId)
        {
            return new ApplyOpts { ScaleAffection = true, Love = ch.Love, Mine = ch.Mine, Source = "card:" + cardId };
        }

        public ApplyOpts With(CritMode crit)
        {
            return new ApplyOpts { ScaleAffection = ScaleAffection, Love = Love, Mine = Mine, Crit = crit, Source = Source };
        }
    }

    public sealed partial class GameSession
    {
        /// <summary>
        /// Effect keys (schema v1):
        ///   &lt;stat&gt;: delta                       any stat from config.startStats
        ///   tension: delta
        ///   setFlag / clearFlag: "x" | ["x","y"]
        ///   remember: "id" (+ "slot": "recent"|"permanent")   forget: "id"
        ///   addItem: "id" | {"id": n}         useItem: "id"
        ///   schedule: {"card":"id","inWeeks":n} | [ … ]
        ///   setRoutine: {"routineId":"option"}
        ///   addTrait: "id"
        ///   incr: {"counter": n}              setCounter: {"counter": n}
        ///   fx: "name"   haptic: "name"   reply: "string.key"
        ///   date: "placeId" | "her_favorite"
        ///   ending: "endingId"                endingCheck: true (evaluate final endings now)
        ///   fact: "id" | ["id"]               what I actually did (counts up fact.&lt;id&gt;)
        ///   impression: "id" | ["id"]         what she was left feeling (counts up imp.&lt;id&gt;)
        ///   tier: "worse"|"mend"|"turn"|"plain"   outcome tier of a perspective outcome (read by Choose, no effect here)
        /// </summary>
        public void ApplyEffects(JObject fx, ApplyOpts o)
        {
            if (fx == null) return;
            foreach (var p in fx.Properties())
            {
                string key = p.Name;
                JToken v = p.Value;
                if (Data.IsStat(key))
                {
                    ApplyStatDelta(key, JsonUtil.AsDouble(v), o);
                    continue;
                }
                switch (key)
                {
                    case "tension":
                        State.Tension = Clamp(State.Tension + (int)JsonUtil.AsDouble(v), 0, 100);
                        break;
                    case "setFlag":
                        foreach (var f in JsonUtil.AsStrings(v)) SetFlag(f, true);
                        break;
                    case "clearFlag":
                        foreach (var f in JsonUtil.AsStrings(v)) SetFlag(f, false);
                        break;
                    case "remember":
                        Remember(v.ToString(), fx.Value<string>("slot") ?? "recent");
                        break;
                    case "slot":
                        break;
                    case "forget":
                        foreach (var m in JsonUtil.AsStrings(v))
                        {
                            State.MemoryRecent.Remove(m);
                            State.MemoryPermanent.Remove(m);
                        }
                        break;
                    case "addItem":
                        if (v.Type == JTokenType.Object)
                        {
                            foreach (var ip in ((JObject)v).Properties()) AddItem(ip.Name, (int)JsonUtil.AsDouble(ip.Value, 1));
                        }
                        else foreach (var id in JsonUtil.AsStrings(v)) AddItem(id, 1);
                        break;
                    case "useItem":
                        foreach (var id in JsonUtil.AsStrings(v)) AddItem(id, -1);
                        break;
                    case "schedule":
                        if (v.Type == JTokenType.Array) foreach (var sc in (JArray)v) Schedule(sc as JObject);
                        else Schedule(v as JObject);
                        break;
                    case "setRoutine":
                        foreach (var rp in ((JObject)v).Properties()) SetRoutineInternal(rp.Name, rp.Value.ToString());
                        break;
                    case "addTrait":
                        foreach (var t in JsonUtil.AsStrings(v)) State.Traits.Add(t);
                        break;
                    case "incr":
                        foreach (var cp in ((JObject)v).Properties())
                            State.Counters[cp.Name] = State.Counter(cp.Name) + (int)JsonUtil.AsDouble(cp.Value, 1);
                        break;
                    case "setCounter":
                        foreach (var cp in ((JObject)v).Properties())
                            State.Counters[cp.Name] = (int)JsonUtil.AsDouble(cp.Value);
                        break;
                    case "fx":
                        Emit(new GameEvent { Type = GameEventType.Fx, Id = v.ToString() });
                        break;
                    case "haptic":
                        Emit(new GameEvent { Type = GameEventType.Haptic, Id = v.ToString() });
                        break;
                    case "reply":
                        EmitReply(v.ToString());
                        break;
                    case "date":
                        DoDate(v.ToString(), o);
                        break;
                    case "ending":
                        _pendingEnding = v.ToString();
                        break;
                    case "endingCheck":
                        if (JsonUtil.IsTruthy(v)) _pendingFinalCheck = true;
                        break;
                    case "fact":
                        foreach (var f in JsonUtil.AsStrings(v)) State.Counters["fact." + f] = State.Fact(f) + 1;
                        break;
                    case "impression":
                        foreach (var f in JsonUtil.AsStrings(v)) State.Counters["imp." + f] = State.Impression(f) + 1;
                        break;
                    case "tier":
                        break;
                    default:
                        Warn("unknown effect '" + key + "' from " + o.Source);
                        break;
                }
            }
        }

        /// <summary>
        /// Order: raw → crit scaling (only the beneficial or harmful direction) → love ×1.5 on gains / mine ×2 on losses
        /// (affection only) → stage multiplier (affection, cards/actions only) → round → per-effect cap → stat bounds.
        /// </summary>
        public void ApplyStatDelta(string stat, double raw, ApplyOpts o)
        {
            double d = PreviewStatDelta(stat, raw, o, true, true);
            int delta = JsonUtil.RoundAway(d);
            int cap;
            if (Data.Config.MaxDeltaPerEffect.TryGetValue(stat, out cap) && cap > 0) delta = Clamp(delta, -cap, cap);
            if (delta == 0) return;

            int old = State.Stat(stat);
            int nv = old + delta;
            int[] b;
            if (Data.Config.StatBounds.TryGetValue(stat, out b) && b != null && b.Length == 2) nv = Clamp(nv, b[0], b[1]);
            State.Stats[stat] = nv;
            if (nv != old)
                Emit(new GameEvent { Type = GameEventType.StatChanged, Id = stat, Old = old, New = nv, Delta = nv - old, Extra = o.Source });
        }

        /// <summary>
        /// Delta after all multipliers, before rounding/caps. emit=false is used by previews.
        /// knowsHidden=false skips her hidden love language / mine (what a player can actually know).
        /// </summary>
        double PreviewStatDelta(string stat, double raw, ApplyOpts o, bool emit, bool knowsHidden)
        {
            double d = raw;
            int polarity = Polarity(stat);
            bool beneficial = d * polarity > 0;
            if (o.Crit == CritMode.Crit && beneficial) d *= Data.Config.Dice.CritMultiplier;
            else if (o.Crit == CritMode.CritFail && !beneficial) d *= Data.Config.Dice.CritFailMultiplier;

            if (stat == "affection" && State.Her != null)
            {
                if (knowsHidden && d > 0 && !string.IsNullOrEmpty(o.Love) && State.Her.Has("love", o.Love))
                {
                    d *= Data.Config.LoveMultiplier;
                    if (emit) Emit(new GameEvent { Type = GameEventType.LoveHit, Id = o.Love });
                }
                if (knowsHidden && d < 0 && !string.IsNullOrEmpty(o.Mine) && State.Her.Has("mine", o.Mine))
                {
                    d *= Data.Config.MineMultiplier;
                    if (emit) Emit(new GameEvent { Type = GameEventType.MineHit, Id = o.Mine });
                }
                if (o.ScaleAffection)
                {
                    double m;
                    if (Data.Config.StageAffectionMultiplier.TryGetValue(State.Stage ?? "", out m)) d *= m;
                    if (d < 0) d *= Data.Config.AffectionLossMultiplier;
                }
            }
            return d;
        }

        int Polarity(string stat)
        {
            int p;
            return Data.Config.StatPolarity != null && Data.Config.StatPolarity.TryGetValue(stat, out p) ? p : 1;
        }

        void SetFlag(string f, bool on)
        {
            bool changed = on ? State.Flags.Add(f) : State.Flags.Remove(f);
            if (changed) Emit(new GameEvent { Type = GameEventType.FlagChanged, Id = f, New = on ? 1 : 0 });
        }

        void Remember(string id, string slot)
        {
            var cfg = Data.Config.Memory;
            if (slot == "permanent")
            {
                if (State.MemoryPermanent.Contains(id)) return;
                State.MemoryPermanent.Add(id);
                while (State.MemoryPermanent.Count > cfg.Permanent) State.MemoryPermanent.RemoveAt(0);
            }
            else
            {
                State.MemoryRecent.Remove(id);
                State.MemoryRecent.Add(id);
                while (State.MemoryRecent.Count > cfg.Recent) State.MemoryRecent.RemoveAt(0);
            }
            Emit(new GameEvent { Type = GameEventType.MemoryAdded, Id = id, Extra = slot });
        }

        void AddItem(string id, int n)
        {
            int old = State.ItemCount(id);
            int nv = Math.Max(0, old + n);
            ItemDef def;
            if (n > 0 && Data.Items.TryGetValue(id, out def) && def.Stack > 0) nv = Math.Min(nv, def.Stack);
            if (nv == old) return;
            State.Items[id] = nv;
            Emit(new GameEvent { Type = GameEventType.ItemChanged, Id = id, Old = old, New = nv, Delta = nv - old });
        }

        void Schedule(JObject sc)
        {
            if (sc == null) return;
            string card = sc.Value<string>("card");
            int inWeeks = sc.Value<int?>("inWeeks") ?? 1;
            if (string.IsNullOrEmpty(card) || !Data.CardMap.ContainsKey(card))
            {
                Warn("schedule: unknown card '" + card + "'");
                return;
            }
            State.Scheduled.Add(new ScheduledCard { CardId = card, DueWeek = State.Week + inWeeks });
        }

        void EmitReply(string key)
        {
            Emit(new GameEvent { Type = GameEventType.Reply, TextKey = key, Id = State.Current != null ? State.Current.CardId : null });
        }

        /// <summary>Picks the her-specific part of a { category: { id: effects } } block and merges it into one effects object.</summary>
        JObject HerModsFor(JObject herMods)
        {
            if (herMods == null || State.Her == null) return null;
            JObject merged = null;
            foreach (var cat in herMods.Properties())
            {
                var byId = cat.Value as JObject;
                if (byId == null) continue;
                foreach (var idp in byId.Properties())
                {
                    if (!State.Her.Has(cat.Name, idp.Name)) continue;
                    var fx = idp.Value as JObject;
                    if (fx == null) continue;
                    if (merged == null) merged = new JObject();
                    foreach (var e in fx.Properties())
                    {
                        if (Data.IsStat(e.Name))
                        {
                            double prev = JsonUtil.AsDouble(merged[e.Name]);
                            merged[e.Name] = prev + JsonUtil.AsDouble(e.Value);
                        }
                        else merged[e.Name] = e.Value.DeepClone();
                    }
                }
            }
            return merged;
        }

        /// <summary>Sum of { category: { id: delta } } entries matching her.</summary>
        int HerBonus(JObject byCategory)
        {
            if (byCategory == null || State.Her == null) return 0;
            double sum = 0;
            foreach (var cat in byCategory.Properties())
            {
                var byId = cat.Value as JObject;
                if (byId == null) continue;
                foreach (var idp in byId.Properties())
                {
                    if (State.Her.Has(cat.Name, idp.Name)) sum += JsonUtil.AsDouble(idp.Value);
                }
            }
            return (int)Math.Round(sum);
        }

        // ------------------------------------------------------------ date

        public RoutineOptionDef CurrentRoutineOption(string routineId)
        {
            RoutineDef r;
            string opt;
            if (!Data.Routines.TryGetValue(routineId, out r) || !State.Routines.TryGetValue(routineId, out opt)) return null;
            foreach (var o in r.Options) if (o.Id == opt) return o;
            return null;
        }

        public string ResolvePlace(string token)
        {
            if (token == "her_favorite")
            {
                if (State.Her != null && State.Her.LikedPlaces.Count > 0) return State.Her.LikedPlaces[0];
                return Data.PlaceList.Count > 0 ? Data.PlaceList[0].Id : null;
            }
            return token;
        }

        public int DateCost(string placeToken)
        {
            PlaceDef p;
            string id = ResolvePlace(placeToken);
            if (id == null || !Data.Places.TryGetValue(id, out p)) return 0;
            var pay = CurrentRoutineOption("payment");
            double mult = pay != null ? pay.CostMult : 1.0;
            return (int)(Math.Round(p.Cost * mult / 100.0, MidpointRounding.AwayFromZero) * 100);
        }

        public string DateReaction(string placeId)
        {
            if (State.Her == null) return "neutral";
            if (State.Her.LikedPlaces.Contains(placeId)) return "liked";
            if (State.Her.DislikedPlaces.Contains(placeId)) return "disliked";
            return "neutral";
        }

        void DoDate(string token, ApplyOpts o)
        {
            string id = ResolvePlace(token);
            PlaceDef p;
            if (id == null || !Data.Places.TryGetValue(id, out p))
            {
                Warn("date: unknown place '" + token + "'");
                return;
            }
            ApplyStatDelta("money", -DateCost(id), ApplyOpts.Plain("date:" + id));

            string reaction = DateReaction(id);
            int aff = p.Affection + (reaction == "liked" ? Data.TasteBonus.Like : reaction == "disliked" ? Data.TasteBonus.Dislike : 0);
            var dateOpts = new ApplyOpts { ScaleAffection = true, Love = "time", Source = "date:" + id };
            ApplyStatDelta("affection", aff, dateOpts);
            if (p.Stamina != 0) ApplyStatDelta("stamina", p.Stamina, dateOpts);
            ApplyEffects(p.Effects, dateOpts);

            var pay = CurrentRoutineOption("payment");
            if (pay != null)
            {
                ApplyEffects(pay.DateEffects, dateOpts);
                ApplyEffects(HerModsFor(pay.HerMods), dateOpts);
            }

            SetFlag("dated_this_week", true);
            SetFlag("first_date_done", true);
            SetFlag("knows_place." + id, true);
            if (State.Flags.Contains("has_memo")) SetFlag("knows_date_taste", true);
            State.Counters["date"] = State.Counter("date") + 1;
            State.LastPlace = id;

            Emit(new GameEvent { Type = GameEventType.Date, Id = id, Extra = reaction });
            EmitReply("date.react." + reaction);
        }

        static int Clamp(int v, int min, int max)
        {
            return v < min ? min : v > max ? max : v;
        }
    }
}
