using System;
using System.Collections.Generic;
using System.Linq;
using LoveSurvival.Core;

namespace LoveSurvival.Sim
{
    /// <summary>Plays the game in place of a human. Must be deterministic for a given seed.</summary>
    public interface IPolicy
    {
        string Name { get; }
        void OnWeekStart(GameSession s);
        /// <summary>null → end the action phase.</summary>
        ActionChoice PickAction(GameSession s);
        int PickChoice(GameSession s);
        double MinigameScore(GameSession s, MinigameDef spec);
    }

    /// <summary>Uniformly random among legal moves. Lower bound / crash finder.</summary>
    public sealed class RandomPolicy : IPolicy
    {
        readonly IRandom _r;
        public RandomPolicy(int seed) { _r = new SeededRandom(SeededRandom.SeedFrom(seed ^ 0x5EED)); }
        public string Name { get { return "random"; } }

        public void OnWeekStart(GameSession s)
        {
            foreach (var r in s.Data.RoutineList)
                if (_r.Chance(0.3)) s.SetRoutine(r.Id, _r.Pick(r.Options).Id);
            if (_r.Chance(0.5)) s.CheckForecast(_r.Chance(0.3));
            if (_r.Chance(0.25)) s.Buy(_r.Pick(s.Data.ItemList).Id);
        }

        public ActionChoice PickAction(GameSession s)
        {
            if (s.State.ActionsLeft <= 0 || _r.Chance(0.05)) return null;
            var ok = s.ListActionChoices().Where(a => a.Check.Ok).ToList();
            return ok.Count == 0 ? null : _r.Pick(ok);
        }

        public int PickChoice(GameSession s)
        {
            return _r.Pick(s.State.Current.Visible);
        }

        public double MinigameScore(GameSession s, MinigameDef spec) { return _r.NextDouble(); }
    }

    /// <summary>
    /// Reasonable player: reads visible traits (personality/situation/contact), not hidden ones (love, mine),
    /// manages stamina/stress/money, picks the choice with the best expected value.
    /// skill: minigame accuracy 0..1, noise: chance to pick a random choice instead.
    /// </summary>
    public sealed class SmartPolicy : IPolicy
    {
        readonly IRandom _r;
        readonly string _name;
        readonly double _skill;
        readonly double _noise;
        readonly bool _shops;

        public SmartPolicy(int seed, string name = "smart", double skill = 0.8, double noise = 0.0, bool shops = true)
        {
            _r = new SeededRandom(SeededRandom.SeedFrom(seed ^ 0x51A7));
            _name = name; _skill = skill; _noise = noise; _shops = shops;
        }

        public string Name { get { return _name; } }

        /// <summary>For leak checks: lets a caller replay a decision without consuming randomness.</summary>
        internal IRandom Rng { get { return _r; } }

        public void OnWeekStart(GameSession s)
        {
            var her = s.State.Her;
            var st = s.State;
            if (her.Has("contact", "caller")) s.SetRoutine("night_call", "daily");
            else if (her.Has("contact", "texter")) s.SetRoutine("night_call", "weekly");
            else s.SetRoutine("night_call", st.Stat("stamina") < 40 ? "alt" : "daily");

            if (her.Has("contact", "frequent")) s.SetRoutine("reply", "fast");
            else if (her.Has("contact", "batch")) s.SetRoutine("reply", "batch");
            else s.SetRoutine("reply", "normal");

            // Weather widget: a habit, not a certainty (0-2 rule 3 — the unchecked "안 봤어요" path must stay reachable).
            if (_r.Chance(0.6)) s.CheckForecast(st.RainChance >= 60);

            s.SetRoutine("report", her.Has("personality", "spontaneous") ? "loose" : "careful");
            s.SetRoutine("payment", her.Has("personality", "planner") || her.Has("situation", "jobseeker") ? "split"
                                   : st.Stat("money") > 450000 ? "me" : "alternate");

            if (!_shops) return;
            int money = st.Stat("money");
            if (st.Week == 1) s.Buy("memo_app");
            if (st.Week >= 2 && money > 280000 && st.ItemCount("flowers") == 0) s.Buy("flowers");
            if (st.Week >= 3 && st.ItemCount("letter_set") == 0) s.Buy("letter_set");
            if (st.Stat("stamina") < 40 && money > 220000) s.Buy("vitamin");
        }

        public ActionChoice PickAction(GameSession s)
        {
            var st = s.State;
            if (st.ActionsLeft <= 0) return null;
            var all = s.ListActionChoices();
            Func<string, string, ActionChoice> get = (a, o) => all.FirstOrDefault(x => x.ActionId == a && x.OptionId == o && x.Check.Ok);

            int stamina = st.Stat("stamina"), stress = st.Stat("stress"), money = st.Stat("money");
            ActionChoice pick = null;
            if (stamina < 25) pick = get("rest", null);
            else if (stress > 65) pick = money > 150000 ? get("drink_with_friend", null) : get("rest", null);
            else if (money < 150000) pick = get("parttime", null);
            else if (!st.ActionsThisWeek.Contains("date") && money > 200000) pick = get("date", BestPlace(s));
            else if (st.Stat("looks") < 50 && st.Week <= 3 && money > 220000) pick = get("haircut", "dandy");

            if (pick == null) pick = stamina >= 30 ? get("exercise", null) : get("contact", null);
            if (pick == null) pick = get("contact", null);
            return pick;
        }

        string BestPlace(GameSession s)
        {
            var her = s.State.Her;
            if (s.State.Flags.Contains("knows_date_taste") && her.LikedPlaces.Count > 0) return her.LikedPlaces[0];
            // Without knowledge: avoid places she already showed she dislikes, otherwise cheap but decent.
            var candidates = s.Data.PlaceList.Select(p => p.Id)
                .Where(id => !(s.State.Flags.Contains("knows_place." + id) && her.DislikedPlaces.Contains(id))).ToList();
            return candidates.Count > 0 ? _r.Pick(candidates) : s.Data.PlaceList[0].Id;
        }

        public int PickChoice(GameSession s)
        {
            var vis = s.State.Current.Visible;
            if (_noise > 0 && _r.Chance(_noise)) return _r.Pick(vis);
            double best = double.NegativeInfinity;
            var bestIdx = new List<int>();
            foreach (int i in vis)
            {
                double v = Value(s, s.Preview(i));
                if (v > best + 1e-9) { best = v; bestIdx.Clear(); bestIdx.Add(i); }
                else if (Math.Abs(v - best) <= 1e-9) bestIdx.Add(i);
            }
            return _r.Pick(bestIdx);
        }

        double Value(GameSession s, ChoicePreview p)
        {
            var st = s.State;
            double stressW = st.Stat("stress") > 60 ? 0.7 : 0.35;
            double staminaW = st.Stat("stamina") < 30 ? 0.3 : 0.1;
            double v = p.Stat("affection") - stressW * p.Stat("stress") + p.Stat("money") / 25000.0 + staminaW * p.Stat("stamina")
                       + 0.5 * p.Stat("sense") + 0.2 * p.Stat("looks");
            foreach (var kv in p.EndingChance)
            {
                double ev;
                switch (kv.Key)
                {
                    case "dating_perfect": ev = 110; break;
                    case "dating_start": ev = 90; break;
                    case "maybe_later": ev = 10; break;
                    case "final": ev = st.Stat("affection") >= 30 ? 10 : -50; break;
                    default: ev = -50; break;
                }
                v += kv.Value * ev;
            }
            return v;
        }

        public double MinigameScore(GameSession s, MinigameDef spec)
        {
            // Skilled players land mostly high; noise models fat fingers.
            double x = _skill * (0.55 + 0.45 * _r.NextDouble()) + (1 - _skill) * _r.NextDouble();
            return Math.Max(0, Math.Min(1, x));
        }
    }
}
