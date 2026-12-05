using System;
using System.Collections.Generic;

namespace LoveSurvival.Core.Analytics
{
    /// <summary>One analytics record: a name and flat properties (strings, numbers, bools). No personal data.</summary>
    public sealed class AnalyticsEvent
    {
        public string Name;
        public Dictionary<string, object> Props = new Dictionary<string, object>();

        public AnalyticsEvent(string name) { Name = name; }

        public AnalyticsEvent With(string key, object value)
        {
            Props[key] = value;
            return this;
        }
    }

    /// <summary>
    /// Turns game events into the soft-launch metrics schema (docs/ANALYTICS.md): run funnel, card funnel and choice
    /// split, rolls, minigames, dates, mines/love hits, endings. Engine-free, so the simulator can produce the same
    /// stream as real players and the metrics script can be tested against known numbers.
    /// The host (Unity) adds install/session ids, timestamps, app and content versions.
    /// </summary>
    public sealed class AnalyticsMapper
    {
        readonly GameSession _s;

        public AnalyticsMapper(GameSession session) { _s = session; }

        public IEnumerable<AnalyticsEvent> Map(GameEvent e)
        {
            var st = _s.State;
            int week = st != null ? st.Week : 0;
            // A designated test scene is not a run: it gets its own events so funnels and choice splits stay clean.
            if (st != null && st.Scenario != null)
            {
                foreach (var a in MapScenario(e, st)) yield return a;
                yield break;
            }
            switch (e.Type)
            {
                case GameEventType.RunStarted:
                {
                    var a = new AnalyticsEvent("run_start");
                    if (st != null && st.Her != null)
                        foreach (var cat in new[] { "personality", "situation", "contact", "love", "mine" })
                            a.With("her_" + cat, st.Her.First(cat));
                    yield return a;
                    break;
                }
                case GameEventType.WeekStarted:
                    yield return Stats(new AnalyticsEvent("week_start").With("week", week));
                    break;
                case GameEventType.ActionDone:
                    yield return new AnalyticsEvent("action").With("week", week).With("action", e.Id).With("option", e.Extra ?? "");
                    break;
                case GameEventType.CardShown:
                    yield return new AnalyticsEvent("card_shown").With("week", week).With("card", e.Id);
                    break;
                case GameEventType.ChoiceMade:
                    yield return new AnalyticsEvent("choice").With("week", week).With("card", e.Id).With("index", e.New).With("type", e.Extra ?? "safe");
                    break;
                case GameEventType.Roll:
                    if (e.Roll != null)
                        yield return new AnalyticsEvent("roll").With("card", e.Id).With("outcome", e.Roll.Outcome.ToString())
                            .With("natural", e.Roll.Natural).With("dc", e.Roll.Dc);
                    break;
                case GameEventType.MinigameResult:
                    yield return new AnalyticsEvent("minigame").With("kind", e.Id ?? "").With("score", Math.Round(e.Score, 2)).With("ok", e.Extra == "ok");
                    break;
                case GameEventType.Date:
                    yield return new AnalyticsEvent("date").With("week", week).With("place", e.Id).With("reaction", e.Extra ?? "");
                    break;
                case GameEventType.MineHit:
                    yield return new AnalyticsEvent("mine_hit").With("week", week).With("mine", e.Id ?? "");
                    break;
                case GameEventType.LoveHit:
                    yield return new AnalyticsEvent("love_hit").With("week", week).With("love", e.Id ?? "");
                    break;
                case GameEventType.Outcome:
                    yield return new AnalyticsEvent("card_outcome").With("week", week).With("card", e.Id).With("index", e.New)
                        .With("mode", e.Mode ?? "").With("tier", e.Extra ?? "");
                    break;
                case GameEventType.Ending:
                    yield return Stats(new AnalyticsEvent("run_end").With("ending", e.Id).With("week", week));
                    break;
            }
        }

        IEnumerable<AnalyticsEvent> MapScenario(GameEvent e, GameState st)
        {
            switch (e.Type)
            {
                case GameEventType.RunStarted:
                {
                    var a = new AnalyticsEvent("scenario_start").With("scenario", st.Scenario);
                    if (st.Her != null)
                        foreach (var cat in new[] { "personality", "situation", "contact", "love", "mine" })
                            a.With("her_" + cat, st.Her.First(cat));
                    yield return a;
                    break;
                }
                case GameEventType.ChoiceMade:
                    yield return new AnalyticsEvent("scenario_choice").With("scenario", st.Scenario).With("card", e.Id).With("index", e.New);
                    break;
                case GameEventType.Outcome:
                    yield return new AnalyticsEvent("scenario_outcome").With("scenario", st.Scenario).With("card", e.Id).With("index", e.New)
                        .With("mode", e.Mode ?? "").With("tier", e.Extra ?? "");
                    break;
                case GameEventType.ScenarioEnded:
                    yield return Stats(new AnalyticsEvent("scenario_end").With("scenario", st.Scenario));
                    break;
            }
        }

        AnalyticsEvent Stats(AnalyticsEvent a)
        {
            var st = _s.State;
            if (st == null) return a;
            foreach (var k in new[] { "affection", "stress", "money", "stamina", "looks" }) a.With(k, st.Stat(k));
            return a;
        }
    }
}
