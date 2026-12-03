using System;
using System.Collections.Generic;

namespace LoveSurvival.Core
{
    public sealed class ActionCheck
    {
        public bool Ok;
        /// <summary>String key: "ui.reason.stamina", "ui.reason.money", "ui.reason.cooldown", "ui.reason.noActions", "ui.reason.requires"</summary>
        public string Reason;
        public int Cost;
        public static ActionCheck Pass(int cost) { return new ActionCheck { Ok = true, Cost = cost }; }
        public static ActionCheck Fail(string reason, int cost) { return new ActionCheck { Ok = false, Reason = reason, Cost = cost }; }
    }

    public sealed class ActionChoice
    {
        public string ActionId;
        public string OptionId;
        public ActionCheck Check;
    }

    public sealed partial class GameSession
    {
        public ActionOptionDef FindOption(ActionDef a, string optionId)
        {
            if (a.Options == null || optionId == null) return null;
            foreach (var o in a.Options) if (o.Id == optionId) return o;
            return null;
        }

        public bool NeedsOption(ActionDef a)
        {
            return (a.Options != null && a.Options.Count > 0) || !string.IsNullOrEmpty(a.OptionsFrom);
        }

        /// <summary>Option ids for an action (place ids for "places").</summary>
        public List<string> OptionIds(ActionDef a)
        {
            var list = new List<string>();
            if (a.OptionsFrom == "places")
            {
                foreach (var p in Data.PlaceList)
                {
                    if (p.Stages == null || p.Stages.Count == 0 || p.Stages.Contains(State.Stage)) list.Add(p.Id);
                }
            }
            else if (a.Options != null)
            {
                foreach (var o in a.Options) list.Add(o.Id);
            }
            return list;
        }

        public ActionCheck CheckAction(string actionId, string optionId)
        {
            ActionDef a;
            if (!Data.Actions.TryGetValue(actionId, out a)) return ActionCheck.Fail("ui.reason.unknown", 0);
            int cost = 0;
            if (a.OptionsFrom == "places") cost = optionId != null ? DateCost(optionId) : 0;
            var opt = FindOption(a, optionId);
            if (opt != null) cost = opt.Cost;

            if (State.Phase != Phase.Actions) return ActionCheck.Fail("ui.reason.phase", cost);
            if (State.ActionsLeft <= 0) return ActionCheck.Fail("ui.reason.noActions", cost);
            if (NeedsOption(a))
            {
                if (optionId == null) return ActionCheck.Fail("ui.reason.option", cost);
                if (a.OptionsFrom == "places" ? !Data.Places.ContainsKey(optionId) : opt == null)
                    return ActionCheck.Fail("ui.reason.option", cost);
            }
            int lastWeek;
            if (a.Cooldown > 0 && State.ActionLastWeek.TryGetValue(a.Id, out lastWeek) && State.Week - lastWeek < a.Cooldown)
                return ActionCheck.Fail("ui.reason.cooldown", cost);
            if (!Conditions.Eval(a.Requires, State) || (opt != null && !Conditions.Eval(opt.Requires, State)))
                return ActionCheck.Fail(StaminaGate(a) ? "ui.reason.stamina" : "ui.reason.requires", cost);
            if (cost > 0 && State.Stat("money") < cost) return ActionCheck.Fail("ui.reason.money", cost);
            return ActionCheck.Pass(cost);
        }

        static bool StaminaGate(ActionDef a)
        {
            var o = a.Requires as Newtonsoft.Json.Linq.JObject;
            return o != null && o.Value<string>("stat") == "stamina";
        }

        /// <summary>Every (action, option) pair with its check — for menus and AI policies.</summary>
        public List<ActionChoice> ListActionChoices()
        {
            var list = new List<ActionChoice>();
            foreach (var a in Data.ActionList)
            {
                if (NeedsOption(a))
                {
                    foreach (var oid in OptionIds(a))
                        list.Add(new ActionChoice { ActionId = a.Id, OptionId = oid, Check = CheckAction(a.Id, oid) });
                }
                else list.Add(new ActionChoice { ActionId = a.Id, Check = CheckAction(a.Id, null) });
            }
            return list;
        }

        /// <summary>Spend one action. Returns false (and changes nothing) when the check fails.</summary>
        public bool DoAction(string actionId, string optionId = null)
        {
            RequirePhase(Phase.Actions);
            RequireNoMinigame();
            var check = CheckAction(actionId, optionId);
            if (!check.Ok) return false;

            var a = Data.Actions[actionId];
            var s = State;
            _pendingEnding = null;
            _pendingFinalCheck = false;
            s.ActionsLeft--;
            s.ActionsThisWeek.Add(a.Id);
            s.Counters["action." + a.Id] = s.Counter("action." + a.Id) + 1;
            s.ActionLastWeek[a.Id] = s.Week;
            Emit(new GameEvent { Type = GameEventType.ActionDone, Id = a.Id, Extra = optionId });

            var opts = new ApplyOpts { ScaleAffection = true, Source = "action:" + a.Id };
            var opt = FindOption(a, optionId);
            if (opt != null && opt.Cost > 0) ApplyStatDelta("money", -opt.Cost, ApplyOpts.Plain("action:" + a.Id));
            ApplyEffects(a.Effects, opts);
            if (opt != null) ApplyEffects(opt.Effects, opts);
            if (a.OptionsFrom == "places") DoDate(optionId, opts);

            var mg = opt != null && opt.Minigame != null ? opt.Minigame : a.Minigame;
            if (mg != null)
            {
                s.Pending = new PendingMinigame { Source = "action", ActionId = a.Id, OptionId = optionId };
                Emit(new GameEvent { Type = GameEventType.MinigameRequested, Id = mg.Kind, Extra = a.Id });
                return true;
            }
            AfterAction();
            return true;
        }

        void AfterAction()
        {
            if (ResolvePendingEnding()) return;
            CheckInstantEndings();
        }

        // ------------------------------------------------------------ shop

        public ActionCheck CheckBuy(string itemId)
        {
            ItemDef it;
            if (!Data.Items.TryGetValue(itemId, out it)) return ActionCheck.Fail("ui.reason.unknown", 0);
            if (State.Phase != Phase.Actions) return ActionCheck.Fail("ui.reason.phase", it.Price);
            if (it.Stages != null && it.Stages.Count > 0 && !it.Stages.Contains(State.Stage)) return ActionCheck.Fail("ui.reason.requires", it.Price);
            if (it.Stack > 0 && State.ItemCount(itemId) >= it.Stack) return ActionCheck.Fail("ui.reason.stack", it.Price);
            if (State.Stat("money") < it.Price) return ActionCheck.Fail("ui.reason.money", it.Price);
            return ActionCheck.Pass(it.Price);
        }

        public bool Buy(string itemId)
        {
            RequireNoMinigame();
            var check = CheckBuy(itemId);
            if (!check.Ok) return false;
            var it = Data.Items[itemId];
            ApplyStatDelta("money", -it.Price, ApplyOpts.Plain("shop:" + itemId));
            AddItem(itemId, 1);
            ApplyEffects(it.OnBuy, ApplyOpts.Plain("shop:" + itemId));
            CheckInstantEndings();
            return true;
        }

        // ------------------------------------------------------------ routines

        public bool SetRoutine(string routineId, string optionId)
        {
            if (State.Phase != Phase.Actions) return false;
            RequireNoMinigame();
            return SetRoutineInternal(routineId, optionId);
        }

        bool SetRoutineInternal(string routineId, string optionId)
        {
            RoutineDef r;
            if (!Data.Routines.TryGetValue(routineId, out r)) return false;
            bool exists = false;
            foreach (var o in r.Options) if (o.Id == optionId) { exists = true; break; }
            if (!exists) return false;
            string old;
            State.Routines.TryGetValue(routineId, out old);
            if (old == optionId) return true;
            State.Routines[routineId] = optionId;
            Emit(new GameEvent { Type = GameEventType.RoutineChanged, Id = routineId, Extra = optionId });
            return true;
        }
    }
}
