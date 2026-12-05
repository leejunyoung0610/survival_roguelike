using System.Collections.Generic;

namespace LoveSurvival.Core
{
    /// <summary>
    /// Designated test scenes (기획서 현황 탭, 판단 3): a scene such as the sudden shower appears in about a quarter of
    /// natural runs, so a phone test plays one natural run first and then shows every tester the same scene.
    /// The situation (week, stats, records, weather) comes from scenarios.json; her profile and the day's perspective
    /// are drawn from the seed exactly as in a normal run. The scene ends when that week's cards are done — follow-ups
    /// it schedules for the same week still play — and no ending is judged.
    /// </summary>
    public sealed partial class GameSession
    {
        public bool IsScenario { get { return State != null && State.Scenario != null; } }

        public void StartScenario(string id, int seed)
        {
            ScenarioDef sc;
            if (id == null || !Data.ScenarioMap.TryGetValue(id, out sc)) throw new GameDataException("unknown scenario '" + id + "'");
            InitRun(seed);
            var s = State;
            s.Scenario = sc.Id;
            s.Week = sc.Week;
            UpdateStage();
            if (!string.IsNullOrEmpty(sc.Stage)) s.Stage = sc.Stage;
            if (sc.Stats != null) foreach (var kv in sc.Stats) s.Stats[kv.Key] = kv.Value;
            if (sc.Flags != null) foreach (var f in sc.Flags) s.Flags.Add(f);
            if (sc.Counters != null) foreach (var kv in sc.Counters) s.Counters[kv.Key] = kv.Value;
            if (!string.IsNullOrEmpty(sc.Place)) s.LastPlace = sc.Place;
            var w = sc.Weather;
            s.RainChance = w != null ? w.Chance : 0;
            s.Rain = w != null && w.Rain;
            s.ForecastChecked = w != null && w.Checked;
            s.Umbrella = w != null && w.Umbrella;
            s.ActionsLeft = 0;
            s.CardSlotsLeft = 0;
            s.Phase = Phase.Cards;
            Emit(new GameEvent { Type = GameEventType.WeekStarted, New = s.Week, Id = s.Stage });
            ShowCard(Data.CardMap[sc.Card]);
        }

        void EndScenario()
        {
            State.Phase = Phase.Ended;
            State.Current = null;
            State.Pending = null;
            Emit(new GameEvent { Type = GameEventType.ScenarioEnded, Id = State.Scenario });
        }
    }
}
