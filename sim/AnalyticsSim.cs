using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using LoveSurvival.Core;
using LoveSurvival.Core.Analytics;
using Newtonsoft.Json;

namespace LoveSurvival.Sim
{
    /// <summary>
    /// Synthetic players → the same analytics stream the Unity AnalyticsService writes (JSONL), plus the ground truth
    /// it was generated from. tools/analytics/metrics.py --truth checks that it recovers those numbers, so the metric
    /// definitions are tested before real soft-launch data exists.
    /// </summary>
    public static class AnalyticsSim
    {
        public static int Run(GameData data, string outPath, int users, int days, int seed)
        {
            var rng = new Random(seed);
            var start = new DateTime(2027, 1, 4, 0, 0, 0, DateTimeKind.Utc);
            var lines = new List<string>();
            var activeDays = new Dictionary<string, HashSet<int>>();
            var installDays = new Dictionary<string, int>();
            int runsStarted = 0, runsEnded = 0;
            var endings = new Dictionary<string, int>();

            for (int u = 0; u < users; u++)
            {
                string install = "u" + u.ToString("D5");
                int d0 = rng.Next(0, days);
                installDays[install] = d0;
                activeDays[install] = new HashSet<int>();
                double stickiness = rng.NextDouble();                 // some players love it, some bounce
                for (int d = d0; d < days; d++)
                {
                    int age = d - d0;
                    double pReturn = age == 0 ? 1.0 : 0.55 * stickiness * Math.Pow(0.88, age - 1) + 0.03;
                    if (rng.NextDouble() > pReturn) continue;
                    activeDays[install].Add(d);
                    string session = "s" + u + "_" + d;
                    var t = start.AddDays(d).AddHours(8 + rng.Next(14)).AddMinutes(rng.Next(60));
                    Action<AnalyticsEvent> write = a =>
                    {
                        t = t.AddSeconds(3 + rng.Next(20));
                        var rec = new Dictionary<string, object>
                        {
                            { "ev", a.Name }, { "ts", t.ToString("yyyy-MM-ddTHH:mm:ss.fffZ") }, { "install", install },
                            { "installDay", start.AddDays(d0).ToString("yyyy-MM-dd") }, { "session", session }, { "app", "0.1.0" }, { "content", 1 },
                        };
                        foreach (var kv in a.Props) rec[kv.Key] = kv.Value;
                        lines.Add(JsonConvert.SerializeObject(rec));
                    };
                    write(new AnalyticsEvent("session_start").With("platform", "Android"));
                    int runs = 1 + (rng.NextDouble() < stickiness * 0.6 ? 1 : 0);
                    for (int r = 0; r < runs; r++)
                    {
                        var g = new GameSession(data);
                        var mapper = new AnalyticsMapper(g);
                        var pol = new SmartPolicy(rng.Next(), "casual", skill: 0.45 + 0.4 * stickiness, noise: 0.3, shops: false);
                        g.StartRun(rng.Next(1, int.MaxValue));
                        runsStarted++;
                        double quitPerCard = 0.04 * (1 - stickiness);
                        int wk = 0, guard = 0;
                        bool quit = false;
                        while (!g.IsEnded && guard++ < 600)
                        {
                            foreach (var e in g.DrainEvents()) foreach (var a in mapper.Map(e)) write(a);
                            if (g.AwaitingMinigame) { g.SubmitMinigame(pol.MinigameScore(g, g.PendingMinigameSpec)); continue; }
                            if (g.State.Phase == Phase.Actions)
                            {
                                if (wk != g.State.Week) { wk = g.State.Week; pol.OnWeekStart(g); }
                                var act = pol.PickAction(g);
                                if (act == null || !g.DoAction(act.ActionId, act.OptionId)) g.EndActions();
                                continue;
                            }
                            if (g.State.Phase == Phase.Cards)
                            {
                                if (rng.NextDouble() < quitPerCard) { quit = true; break; }
                                g.Choose(pol.PickChoice(g));
                            }
                        }
                        foreach (var e in g.DrainEvents()) foreach (var a in mapper.Map(e)) write(a);
                        if (!quit && g.IsEnded)
                        {
                            runsEnded++;
                            endings[g.State.EndingId] = endings.TryGetValue(g.State.EndingId, out var c) ? c + 1 : 1;
                        }
                        if (quit) break;
                    }
                    write(new AnalyticsEvent("app_pause"));
                }
            }

            // Ground truth with the same definitions metrics.py documents.
            Func<int, double> retention = n =>
            {
                var cohort = installDays.Where(kv => kv.Value + n <= days - 1).Select(kv => kv.Key).ToList();
                if (cohort.Count == 0) return double.NaN;
                return cohort.Count(i => activeDays[i].Contains(installDays[i] + n)) / (double)cohort.Count;
            };
            var truth = new Dictionary<string, object>
            {
                { "installs", users }, { "d1", Math.Round(retention(1), 6) }, { "d7", Math.Round(retention(7), 6) },
                { "runs_started", runsStarted }, { "runs_ended", runsEnded },
                { "completion", Math.Round(runsEnded / (double)runsStarted, 6) }, { "endings", endings },
            };
            File.WriteAllLines(outPath, lines);
            File.WriteAllText(Path.ChangeExtension(outPath, ".truth.json"), JsonConvert.SerializeObject(truth, Formatting.Indented));
            Console.WriteLine("wrote " + lines.Count + " events (" + users + " installs, " + days + " days) → " + outPath);
            return 0;
        }
    }
}
