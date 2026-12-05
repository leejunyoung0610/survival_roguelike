using System;
using System.Collections.Generic;
using System.Linq;
using LoveSurvival.Core;

namespace LoveSurvival.Sim
{
    /// <summary>
    /// --scenarios: what a designated test scene will show testers. For every seed the scene opens with a new her and a
    /// freshly drawn perspective; at the scene's card every visible answer is judged under that same draw (the way Choose
    /// judges it), so each answer gets the full distribution of what it would have led to — not only the answers a
    /// strategy happened to pick. With --testers N it also says how many of N testers who give that answer should expect
    /// each result. Seeds are the run numbers, from --seed (default 1).
    /// </summary>
    public static class ScenarioReport
    {
        static readonly string[] Tiers = { "worse", "mend", "turn", "plain" };
        static readonly Dictionary<string, string> TierKo = new Dictionary<string, string>
        { { "worse", "악화" }, { "mend", "봉합" }, { "turn", "반전" }, { "plain", "평범" } };

        sealed class Probe : IPolicy
        {
            readonly IPolicy _p;
            readonly string _card;
            public readonly Dictionary<string, int> Modes = new Dictionary<string, int>();
            public readonly Dictionary<int, Dictionary<string, int>> Tiers = new Dictionary<int, Dictionary<string, int>>();
            public readonly Dictionary<int, int> Visible = new Dictionary<int, int>();
            public int Seen;

            public Probe(IPolicy p, string card) { _p = p; _card = card; }
            public string Name { get { return _p.Name; } }
            public void OnWeekStart(GameSession s) { _p.OnWeekStart(s); }
            public ActionChoice PickAction(GameSession s) { return _p.PickAction(s); }
            public double MinigameScore(GameSession s, MinigameDef spec) { return _p.MinigameScore(s, spec); }

            public int PickChoice(GameSession s)
            {
                var inst = s.State.Current;
                if (inst.CardId == _card && inst.Mode != null && Seen == 0)
                {
                    Seen++;
                    Modes[inst.Mode] = (Modes.ContainsKey(inst.Mode) ? Modes[inst.Mode] : 0) + 1;
                    var card = s.CurrentCard;
                    foreach (int i in inst.Visible)
                    {
                        var fx = s.ModeOutcomeFor(card.Choices[i], inst.Mode);
                        string tier = fx != null && fx["tier"] != null ? (string)fx["tier"] : "plain";
                        if (!Tiers.ContainsKey(i)) Tiers[i] = new Dictionary<string, int>();
                        Tiers[i][tier] = (Tiers[i].ContainsKey(tier) ? Tiers[i][tier] : 0) + 1;
                        Visible[i] = (Visible.ContainsKey(i) ? Visible[i] : 0) + 1;
                    }
                }
                return _p.PickChoice(s);
            }
        }

        public static int Run(GameData data, int runs, int seed0, string testersArg)
        {
            int testers = testersArg != null ? int.Parse(testersArg) : 10;
            int warnings = 0;
            if (data.Scenarios.Count == 0) Console.WriteLine("지정 장면 없음 (scenarios.json)");
            foreach (var sc in data.Scenarios)
            {
                var card = data.CardMap[sc.Card];
                var modes = new Dictionary<string, int>();
                var tiers = new Dictionary<int, Dictionary<string, int>>();
                var visible = new Dictionary<int, int>();
                int ended = 0;
                for (int i = 0; i < runs; i++)
                {
                    int sd = seed0 + i;
                    var probe = new Probe(new PerspectivePolicy(sd, "coin"), sc.Card);
                    var r = Runner.Play(data, sd, probe, scenario: sc.Id);
                    warnings += r.Warnings.Count;
                    if (r.ScenarioEnded == sc.Id) ended++;
                    foreach (var kv in probe.Modes) modes[kv.Key] = (modes.ContainsKey(kv.Key) ? modes[kv.Key] : 0) + kv.Value;
                    foreach (var kv in probe.Visible) visible[kv.Key] = (visible.ContainsKey(kv.Key) ? visible[kv.Key] : 0) + kv.Value;
                    foreach (var kv in probe.Tiers)
                    {
                        if (!tiers.ContainsKey(kv.Key)) tiers[kv.Key] = new Dictionary<string, int>();
                        foreach (var t in kv.Value) tiers[kv.Key][t.Key] = (tiers[kv.Key].ContainsKey(t.Key) ? tiers[kv.Key][t.Key] : 0) + t.Value;
                    }
                }

                int total = modes.Values.Sum();
                Console.WriteLine("════════ " + sc.Id + " · " + data.Strings.Raw(sc.Title) + " ════════");
                Console.WriteLine("  " + sc.Note);
                Console.WriteLine("  시드 " + seed0 + "–" + (seed0 + runs - 1) + " · 장면 끝까지 " + ended + "/" + runs);
                Console.WriteLine("  그날의 관점  " + string.Join("  ", modes.OrderByDescending(k => k.Value)
                    .Select(k => k.Key + "(" + (SessionFace(card, k.Key) ?? "-") + ") " + Pct(k.Value / (double)total))));
                Console.WriteLine("  답마다 그 판에서 고르면 받았을 결과 (같은 관점으로 판정):");
                foreach (var kv in tiers.OrderBy(k => k.Key))
                {
                    int n = visible[kv.Key];
                    var ch = card.Choices[kv.Key];
                    string label = data.Strings.Raw(ch.Label).Replace("\"", "");
                    if (label.Length > 26) label = label.Substring(0, 25) + "…";
                    Console.WriteLine("   " + (kv.Key + 1) + ". " + label + " [" + (string.IsNullOrEmpty(ch.Stance) ? "-" : ch.Stance) + "]");
                    Console.WriteLine("      " + string.Join("  ", Tiers.Select(t => TierKo[t] + " " + Pct((kv.Value.ContainsKey(t) ? kv.Value[t] : 0) / (double)n))));
                    double pw = (kv.Value.ContainsKey("worse") ? kv.Value["worse"] : 0) / (double)n;
                    double pt = (kv.Value.ContainsKey("turn") ? kv.Value["turn"] : 0) / (double)n;
                    Console.WriteLine("      이 답을 고른 테스터 " + testers + "명 중 평균 악화 " + (pw * testers).ToString("0.0") + "명 · 반전 " + (pt * testers).ToString("0.0")
                                      + "명 · 1명 이상 악화될 확률 " + Pct(1 - Math.Pow(1 - pw, testers)));
                }
                Console.WriteLine();
            }
            Console.WriteLine(warnings == 0 ? "warnings: 0" : "WARNINGS: " + warnings);
            return warnings == 0 ? 0 : 1;
        }

        static string SessionFace(CardDef c, string mode)
        {
            var m = GameSession.FindMode(c, mode);
            return m != null ? m.Face : null;
        }

        static string Pct(double x) { return (x * 100).ToString("0.0") + "%"; }
    }
}
