using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using LoveSurvival.Core;
using Newtonsoft.Json;

namespace LoveSurvival.Sim
{
    public sealed class RunResult
    {
        public int Seed;
        public string Ending;
        public int EndWeek;
        public Dictionary<string, int> Stats;
        public string Personality, Situation, Contact, Love, Mine;
        public List<string> Cards = new List<string>();
        public List<string> Choices = new List<string>();      // "cardId#index"
        public List<string> Rolls = new List<string>();        // "cardId#index:Outcome"
        public List<string> Warnings = new List<string>();
        public int MineHits, LoveHits, Minigames, Haptics;
        /// <summary>Perspective cards (기획서 0-3): "cardId#choice:mode:tier" per decision.</summary>
        public List<string> Outcomes = new List<string>();
        /// <summary>Set when a designated test scene finished (its id).</summary>
        public string ScenarioEnded;
        public List<string> Log = new List<string>();
    }

    public static class Runner
    {
        public static RunResult Play(GameData data, int seed, IPolicy policy, bool log = false, Func<GameSession, bool> stopAt = null,
                                     GameSession resume = null, string scenario = null, Action<GameSession, GameEvent> onEvent = null)
        {
            var s = resume ?? new GameSession(data);
            if (resume == null)
            {
                if (scenario != null) s.StartScenario(scenario, seed);
                else s.StartRun(seed);
            }
            var res = new RunResult { Seed = seed };
            int lastWeekStarted = -1;
            int guard = 0;
            string pendingChoice = null;

            while (!s.IsEnded && guard++ < 2000)
            {
                Collect(s, res, log, ref pendingChoice, onEvent);
                if (stopAt != null && stopAt(s)) return res;

                if (s.AwaitingMinigame)
                {
                    s.SubmitMinigame(policy.MinigameScore(s, s.PendingMinigameSpec));
                    continue;
                }
                if (s.State.Phase == Phase.Actions)
                {
                    if (lastWeekStarted != s.State.Week)
                    {
                        lastWeekStarted = s.State.Week;
                        policy.OnWeekStart(s);
                        Collect(s, res, log, ref pendingChoice, onEvent);
                    }
                    var a = policy.PickAction(s);
                    if (a == null || !s.DoAction(a.ActionId, a.OptionId)) s.EndActions();
                    continue;
                }
                if (s.State.Phase == Phase.Cards)
                {
                    int i = policy.PickChoice(s);
                    pendingChoice = s.State.Current.CardId + "#" + i;
                    res.Choices.Add(pendingChoice);
                    if (log) res.Log.Add("    ▶ " + s.Text(s.CurrentCard.Choices[i].Label));
                    s.Choose(i);
                    continue;
                }
            }
            Collect(s, res, log, ref pendingChoice, onEvent);
            if (!s.IsEnded) res.Warnings.Add("run did not end (guard)");

            var st = s.State;
            res.Ending = st.EndingId;
            res.EndWeek = st.Week;
            res.Stats = new Dictionary<string, int>(st.Stats);
            res.Personality = st.Her.First("personality");
            res.Situation = st.Her.First("situation");
            res.Contact = st.Her.First("contact");
            res.Love = st.Her.First("love");
            res.Mine = st.Her.First("mine");
            return res;
        }

        static void Collect(GameSession s, RunResult res, bool log, ref string pendingChoice, Action<GameSession, GameEvent> onEvent)
        {
            foreach (var e in s.DrainEvents())
            {
                if (onEvent != null) onEvent(s, e);
                switch (e.Type)
                {
                    case GameEventType.CardShown:
                        res.Cards.Add(e.Id);
                        if (log)
                        {
                            var c = s.Data.CardMap[e.Id];
                            res.Log.Add("  [" + c.Id + "] " + s.SpeakerName(c.Speaker) + ": " + e.Text.Replace("\n", " / ")
                                        + (e.Face != null ? "   (표정: " + e.Face + ")" : ""));
                        }
                        break;
                    case GameEventType.Roll:
                        if (pendingChoice != null) res.Rolls.Add(pendingChoice + ":" + e.Roll.Outcome);
                        if (log) res.Log.Add("      🎲 d20 " + e.Roll.Natural + " + " + e.Roll.Modifier + " = " + e.Roll.Total + " vs " + e.Roll.Dc + " → " + e.Roll.Outcome
                                             + (e.Roll.Terms.Count > 0 ? "  (" + string.Join(", ", e.Roll.Terms.Select(t => t.Key + (t.Value >= 0 ? "+" : "") + t.Value)) + ")" : ""));
                        break;
                    case GameEventType.Outcome:
                        res.Outcomes.Add(e.Id + "#" + e.New + ":" + e.Mode + ":" + e.Extra);
                        if (log) res.Log.Add("      👁 그날의 관점: " + e.Mode + " → " + e.Extra);
                        break;
                    case GameEventType.Forecast:
                        if (log) res.Log.Add("  ☂ 일기예보 확인: 강수확률 " + e.New + "%" + (e.Extra == "umbrella" ? " · 우산 챙김" : ""));
                        break;
                    case GameEventType.Reply:
                        if (log) res.Log.Add("      💬 " + e.Text);
                        break;
                    case GameEventType.StatChanged:
                        if (log) res.Log.Add("        " + e.Id + " " + (e.Delta >= 0 ? "+" : "") + e.Delta + " → " + e.New + "   (" + e.Extra + ")");
                        break;
                    case GameEventType.MineHit:
                        res.MineHits++;
                        if (log) res.Log.Add("      💥 " + e.Text);
                        break;
                    case GameEventType.LoveHit:
                        res.LoveHits++;
                        if (log) res.Log.Add("      💘 " + e.Text);
                        break;
                    case GameEventType.MinigameRequested:
                        res.Minigames++;
                        break;
                    case GameEventType.MinigameResult:
                        if (log) res.Log.Add("      🎮 " + e.Id + " score " + e.Score.ToString("0.00") + " → " + e.Extra);
                        break;
                    case GameEventType.Haptic:
                        res.Haptics++;
                        break;
                    case GameEventType.Warning:
                        res.Warnings.Add(e.Extra);
                        break;
                    case GameEventType.WeekStarted:
                        if (log) res.Log.Add("── " + e.New + "주차 ──  호감 " + s.State.Stat("affection") + " · 스트레스 " + s.State.Stat("stress")
                                             + " · 돈 " + s.State.Stat("money").ToString("N0") + " · 체력 " + s.State.Stat("stamina") + " · 외모 " + s.State.Stat("looks"));
                        break;
                    case GameEventType.ActionDone:
                        if (log) res.Log.Add("  ▷ 행동: " + s.Text(s.Data.Actions[e.Id].Name) + (e.Extra != null ? " (" + OptionName(s, e.Id, e.Extra) + ")" : ""));
                        break;
                    case GameEventType.WeekEnding:
                        if (log) res.Log.Add("  · 주간 정산");
                        break;
                    case GameEventType.Ending:
                        if (log) res.Log.Add("★ 엔딩: " + e.Text);
                        break;
                    case GameEventType.ScenarioEnded:
                        res.ScenarioEnded = e.Id;
                        if (log) res.Log.Add("■ 지정 장면 끝: " + e.Id);
                        break;
                }
            }
        }

        static string OptionName(GameSession s, string actionId, string optionId)
        {
            var a = s.Data.Actions[actionId];
            if (a.OptionsFrom == "places") return s.PlaceName(optionId);
            var o = s.FindOption(a, optionId);
            return o != null ? s.Text(o.Name) : optionId;
        }
    }

    sealed class NullPainter : LoveSurvival.Stage.IPainter
    {
        public void Line(LoveSurvival.Stage.V2 a, LoveSurvival.Stage.V2 b, float w, LoveSurvival.Stage.Rgba c) { Guard(a); Guard(b); }
        public void Circle(LoveSurvival.Stage.V2 c, float r, LoveSurvival.Stage.Rgba col) { Guard(c); }
        public void Ring(LoveSurvival.Stage.V2 c, float r, float w, LoveSurvival.Stage.Rgba col) { Guard(c); }
        public void Box(LoveSurvival.Stage.V2 c, float w, float h, float r, float a, LoveSurvival.Stage.Rgba col) { Guard(c); }
        public void Text(LoveSurvival.Stage.V2 c, string t, float s, LoveSurvival.Stage.Rgba col) { Guard(c); }
        public void Image(LoveSurvival.Stage.SpriteInfo sp, LoveSurvival.Stage.V2 c, float sx, float sy, float a, LoveSurvival.Stage.Rgba t)
        {
            Guard(c);
            if (sp == null) throw new InvalidOperationException("null sprite");
            if (float.IsNaN(sx) || float.IsNaN(sy) || float.IsNaN(a)) throw new InvalidOperationException("non-finite sprite transform: " + sp.Id);
            Used[sp.Id] = sp;
        }
        public void ImageRect(LoveSurvival.Stage.SpriteInfo sp, float x, float y, float w, float h, float u0, float v0, float u1, float v1, LoveSurvival.Stage.Rgba t)
        {
            if (sp == null) throw new InvalidOperationException("null sprite");
            if (u0 < -0.001f || v0 < -0.001f || u1 > 1.001f || v1 > 1.001f || u1 <= u0 || v1 <= v0) throw new InvalidOperationException("bad uv for " + sp.Id);
            Used[sp.Id] = sp;
        }
        public static readonly Dictionary<string, LoveSurvival.Stage.SpriteInfo> Used = new Dictionary<string, LoveSurvival.Stage.SpriteInfo>();
        static void Guard(LoveSurvival.Stage.V2 v)
        {
            if (float.IsNaN(v.X) || float.IsNaN(v.Y) || float.IsInfinity(v.X) || float.IsInfinity(v.Y))
                throw new InvalidOperationException("non-finite coordinate");
        }
    }

    public static class Program
    {
        static int Main(string[] args)
        {
            Console.OutputEncoding = Encoding.UTF8;
            string dataDir = Arg(args, "--data") ?? FindDataDir();
            int runs = int.Parse(Arg(args, "--runs") ?? "5000");
            int seed0 = int.Parse(Arg(args, "--seed") ?? "1");
            string policyArg = Arg(args, "--policy") ?? "all";
            string jsonOut = Arg(args, "--json");
            string story = Arg(args, "--story");

            GameData data;
            try { data = GameData.Load(new FolderSource(dataDir), "ko"); }
            catch (GameDataException e) { Console.Error.WriteLine("DATA ERROR: " + e.Message); return 2; }
            Console.WriteLine("data: " + dataDir + "  cards=" + data.Cards.Count + " strings=" + data.Strings.Count);

            if (args.Contains("--selftest")) return SelfTest(data);
            // Rendered images get committed (README, docs/), so they use placeholder art unless asked otherwise.
            Art.PublicOnly = !args.Contains("--private-art");
            if (!Art.PublicOnly) Console.WriteLine("WARNING: rendering with private art — do not commit these images.");
            string snapDir = Arg(args, "--snapshots");
            if (snapDir != null) return Snapshots.Run(snapDir);
            string stageDir = Arg(args, "--stage");
            if (stageDir != null) return StageSheet.Run(data, stageDir, int.Parse(Arg(args, "--seed") ?? "7"));
            string analyticsOut = Arg(args, "--analytics");
            if (analyticsOut != null)
                return AnalyticsSim.Run(data, analyticsOut, int.Parse(Arg(args, "--users") ?? "500"), int.Parse(Arg(args, "--days") ?? "21"), int.Parse(Arg(args, "--seed") ?? "1"));
            string packDir = Arg(args, "--verify-pack");
            if (packDir != null) return ContentTests.VerifyFolder(packDir, Arg(args, "--remote") ?? Path.Combine(dataDir, "remote.json"));
            string placesDir = Arg(args, "--places");
            if (placesDir != null) return StageSheet.Places(data, placesDir);

            if (args.Contains("--modes")) return ModesReport.Run(data, int.Parse(Arg(args, "--runs") ?? "2000"), seed0, jsonOut);
            if (args.Contains("--scenarios")) return ScenarioReport.Run(data, int.Parse(Arg(args, "--runs") ?? "2000"), seed0, Arg(args, "--testers"));

            if (story != null)
            {
                int sd = int.Parse(story);
                var pol = MakePolicy(Arg(args, "--policy") ?? "smart", sd);
                string scenario = Arg(args, "--scenario");
                var r = Runner.Play(data, sd, pol, log: true, scenario: scenario);
                var probe = new GameSession(data); probe.StartRun(sd);
                var her = probe.State.Her;
                Console.WriteLine("seed " + sd + " · " + pol.Name + (scenario != null ? " · 지정 장면 " + scenario : "") + " · 그녀: " + her.Name + " / " + string.Join(", ",
                    new[] { "personality", "situation", "contact", "love", "mine", "sensitive", "asks", "repair" }
                        .Where(c => her.Elements.ContainsKey(c)).Select(c => probe.Text("her." + c + "." + her.First(c))))
                    + " · look " + string.Join(" ", her.Look.OrderBy(kv => kv.Key).Select(kv => kv.Key + "=" + kv.Value)));
                foreach (var line in r.Log) Console.WriteLine(line);
                foreach (var w in r.Warnings) Console.WriteLine("WARN " + w);
                return r.Warnings.Count == 0 ? 0 : 1;
            }

            var policies = policyArg == "all" ? new[] { "random", "casual", "smart" } : policyArg.Split(',');
            var report = new Dictionary<string, object>();
            int warnings = 0;
            foreach (var p in policies)
            {
                var results = new List<RunResult>(runs);
                for (int i = 0; i < runs; i++)
                {
                    int sd = seed0 + i;
                    results.Add(Runner.Play(data, sd, MakePolicy(p, sd)));
                }
                warnings += results.Sum(r => r.Warnings.Count);
                report[p] = Report(data, p, results);
            }
            if (jsonOut != null)
            {
                File.WriteAllText(jsonOut, JsonConvert.SerializeObject(report, Formatting.Indented));
                Console.WriteLine("\nreport → " + jsonOut);
            }
            Console.WriteLine(warnings == 0 ? "\nwarnings: 0" : "\nWARNINGS: " + warnings);
            return warnings == 0 ? 0 : 1;
        }

        static IPolicy MakePolicy(string name, int seed)
        {
            switch (name)
            {
                case "random": return new RandomPolicy(seed);
                case "casual": return new SmartPolicy(seed, "casual", skill: 0.4, noise: 0.3, shops: false);
                case "smart": return new SmartPolicy(seed);
                case "always_her":
                case "always_keep":
                case "history":
                case "reader":
                case "coin":
                    return new PerspectivePolicy(seed, name);
                default: throw new ArgumentException("unknown policy " + name);
            }
        }

        static Dictionary<string, object> Report(GameData data, string policy, List<RunResult> rs)
        {
            int n = rs.Count;
            Console.WriteLine();
            Console.WriteLine("════════ policy: " + policy + "  (" + n + " runs) ════════");

            var endings = rs.GroupBy(r => r.Ending ?? "(none)").OrderByDescending(g => g.Count()).ToDictionary(g => g.Key, g => (double)g.Count() / n);
            Console.WriteLine("엔딩 분포");
            foreach (var kv in endings) Console.WriteLine("  " + kv.Key.PadRight(16) + Pct(kv.Value) + "  " + Bar(kv.Value));

            Console.WriteLine("최종 수치 (평균 / p10 / p90)");
            var statSummary = new Dictionary<string, object>();
            foreach (var stat in data.Config.StartStats.Keys)
            {
                var vals = rs.Select(r => (double)r.Stats[stat]).OrderBy(x => x).ToList();
                double avg = vals.Average(), p10 = vals[(int)(n * 0.1)], p90 = vals[Math.Min(n - 1, (int)(n * 0.9))];
                statSummary[stat] = new { avg, p10, p90 };
                Console.WriteLine("  " + stat.PadRight(10) + avg.ToString("0.0").PadLeft(10) + p10.ToString("0").PadLeft(10) + p90.ToString("0").PadLeft(10));
            }

            Console.WriteLine("카드 등장률 (런 대비)");
            var cardRate = new Dictionary<string, double>();
            foreach (var c in data.Cards)
            {
                double rate = (double)rs.Count(r => r.Cards.Contains(c.Id)) / n;
                cardRate[c.Id] = rate;
                Console.WriteLine("  " + c.Id.PadRight(26) + Pct(rate) + "  " + Bar(rate) + (rate == 0 ? "  ← 미등장" : ""));
            }

            Console.WriteLine("판정 결과 (선택지별 성공률, 표본 ≥ 30)");
            var rolls = rs.SelectMany(r => r.Rolls).Select(x => x.Split(':')).GroupBy(x => x[0]).OrderBy(g => g.Key);
            var rollSummary = new Dictionary<string, object>();
            foreach (var g in rolls)
            {
                int total = g.Count();
                if (total < 30) continue;
                double ok = (double)g.Count(x => x[1] == "Success" || x[1] == "Crit") / total;
                double crit = (double)g.Count(x => x[1] == "Crit") / total;
                rollSummary[g.Key] = new { total, success = ok, crit };
                Console.WriteLine("  " + g.Key.PadRight(28) + " n=" + total.ToString().PadLeft(6) + "  성공 " + Pct(ok) + "  대성공 " + Pct(crit));
            }

            Console.WriteLine("성격별 연애 성사율 (dating_start + dating_perfect)");
            var byPers = new Dictionary<string, double>();
            foreach (var g in rs.GroupBy(r => r.Personality).OrderBy(g => g.Key))
            {
                double rate = (double)g.Count(r => r.Ending == "dating_start" || r.Ending == "dating_perfect") / g.Count();
                byPers[g.Key] = rate;
                Console.WriteLine("  " + g.Key.PadRight(14) + Pct(rate) + "  " + Bar(rate));
            }

            // Setbacks (억까): negative-tone cards a run, and the share of runs with at least one.
            var negIds = new HashSet<string>(data.Cards.Where(c => c.Tone == "negative").Select(c => c.Id));
            double neg = rs.Average(r => r.Cards.Count(negIds.Contains));
            double negAny = (double)rs.Count(r => r.Cards.Any(negIds.Contains)) / n;
            Console.WriteLine("억까(부정 카드): 런당 " + neg.ToString("0.00") + " · 1장 이상 " + Pct(negAny));

            double mine = rs.Average(r => r.MineHits), love = rs.Average(r => r.LoveHits), mg = rs.Average(r => r.Minigames), hp = rs.Average(r => r.Haptics);
            Console.WriteLine("런당 평균: 지뢰 " + mine.ToString("0.00") + " · 사랑의 언어 적중 " + love.ToString("0.00") + " · 미니게임 " + mg.ToString("0.00") + " · 진동 " + hp.ToString("0.0")
                              + " · 카드 " + rs.Average(r => r.Cards.Count).ToString("0.0"));

            return new Dictionary<string, object>
            {
                { "runs", n }, { "endings", endings }, { "stats", statSummary }, { "cardRate", cardRate },
                { "rolls", rollSummary }, { "datingByPersonality", byPers },
                { "avgMineHits", mine }, { "avgLoveHits", love }, { "avgMinigames", mg }, { "avgHaptics", hp },
                { "avgSetbacks", neg }, { "runsWithSetback", negAny },
            };
        }

        // ------------------------------------------------------------ self test

        static int SelfTest(GameData data)
        {
            int fails = 0;
            Action<bool, string> check = (ok, name) =>
            {
                Console.WriteLine((ok ? "  PASS " : "  FAIL ") + name);
                if (!ok) fails++;
            };

            // 1. Determinism: same seed + same policy → identical runs.
            for (int sd = 1; sd <= 50; sd++)
            {
                var a = Runner.Play(data, sd, new SmartPolicy(sd), log: true);
                var b = Runner.Play(data, sd, new SmartPolicy(sd), log: true);
                if (!a.Log.SequenceEqual(b.Log)) { check(false, "determinism seed " + sd); break; }
                if (sd == 50) check(true, "determinism (50 seeds, full event logs identical)");
            }

            // 2. Save/load mid-run continues identically.
            bool saveOk = true;
            for (int sd = 100; sd < 140 && saveOk; sd++)
            {
                var straight = Runner.Play(data, sd, new SmartPolicy(sd), log: true);

                var polA = new SmartPolicy(sd);
                var s1 = new GameSession(data);
                s1.StartRun(sd);
                var head = Runner.Play(data, sd, polA, log: true, stopAt: x => x.State.Week == 3 && x.State.Phase == Phase.Cards, resume: s1);
                if (s1.IsEnded) continue; // ended before week 3: nothing to resume
                string json = s1.SaveJson();
                var s2 = new GameSession(data);
                s2.LoadJson(json);
                var tail = Runner.Play(data, sd, polA, log: true, resume: s2);
                var joined = head.Log.Concat(tail.Log).ToList();
                if (!joined.SequenceEqual(straight.Log) || tail.Ending != straight.Ending) saveOk = false;
            }
            check(saveOk, "save/load at week 3 card phase reproduces the uninterrupted run");

            // 2b. A save from before a look part existed (no "preset": 2026-12-03) gets one from the seed on load,
            //     the same one every time, without touching the game RNG — and the run continues identically.
            {
                int filled = 0, unstable = 0, rngMoved = 0, diverged = 0, total = 0;
                var presets = data.HerGen.Looks["preset"];
                for (int sd = 200; sd < 400; sd++)
                {
                    var straight = Runner.Play(data, sd, new SmartPolicy(sd), log: true);
                    var pol = new SmartPolicy(sd);
                    var s1 = new GameSession(data);
                    s1.StartRun(sd);
                    var head = Runner.Play(data, sd, pol, log: true, stopAt: x => x.State.Week == 2 && x.State.Phase == Phase.Cards, resume: s1);
                    if (s1.IsEnded) continue;
                    total++;
                    var jo = Newtonsoft.Json.Linq.JObject.Parse(s1.SaveJson());
                    ((Newtonsoft.Json.Linq.JObject)jo["Her"]["Look"]).Remove("preset");
                    string old = jo.ToString(Formatting.None);
                    var a = new GameSession(data); a.LoadJson(old);
                    var b = new GameSession(data); b.LoadJson(old);
                    string pa, pb;
                    a.State.Her.Look.TryGetValue("preset", out pa);
                    b.State.Her.Look.TryGetValue("preset", out pb);
                    if (pa != null && presets.Contains(pa)) filled++;
                    if (pa != pb) unstable++;
                    if (a.Rng.State != s1.Rng.State) rngMoved++;
                    var tail = Runner.Play(data, sd, pol, log: true, resume: a);
                    if (!head.Log.Concat(tail.Log).SequenceEqual(straight.Log) || tail.Ending != straight.Ending) diverged++;
                }
                check(total > 0 && filled == total && unstable == 0 && rngMoved == 0 && diverged == 0,
                      "old save without a look preset: " + filled + "/" + total + " get one on load, same twice, RNG untouched, run identical"
                      + (unstable + rngMoved + diverged > 0 ? " — unstable " + unstable + ", rng moved " + rngMoved + ", diverged " + diverged : ""));
            }

            // 3. Korean particles.
            check(Strings.Particle("지은", "이가") == "이" && Strings.Particle("수아", "이가") == "가"
                  && Strings.Particle("윤서", "을를") == "를" && Strings.Particle("혜원", "과와") == "과", "josa (이/가, 을/를, 과/와)");

            // 4. Every string key referenced by cards exists (runtime view of the validator rule).
            var missing = new List<string>();
            foreach (var c in data.Cards)
            {
                foreach (var k in new[] { c.Text }.Concat(c.Variants?.Select(v => v.Text) ?? new string[0]))
                    if (!data.Strings.Has(k)) missing.Add(k);
                foreach (var ch in c.Choices)
                {
                    if (!data.Strings.Has(ch.Label)) missing.Add(ch.Label);
                    if (ch.Reply != null && !data.Strings.Has(ch.Reply)) missing.Add(ch.Reply);
                }
            }
            check(missing.Count == 0, "card strings present" + (missing.Count > 0 ? " — missing: " + string.Join(", ", missing.Take(5)) : ""));

            // 5. 3000 random runs: no warnings, no stuck runs, every run ends.
            int warn = 0, stuck = 0;
            for (int sd = 1; sd <= 3000; sd++)
            {
                var r = Runner.Play(data, sd, new RandomPolicy(sd));
                warn += r.Warnings.Count;
                if (r.Ending == null) stuck++;
            }
            check(warn == 0 && stuck == 0, "3000 random runs: warnings=" + warn + " stuck=" + stuck);

            // 6. Her generation covers all 1,920 trait combinations eventually (sample 20k seeds).
            var combos = new HashSet<string>();
            for (int sd = 1; sd <= 20000; sd++)
            {
                var g = new GameSession(data);
                g.StartRun(sd);
                var h = g.State.Her;
                combos.Add(string.Join("|", new[] { "personality", "situation", "contact", "love", "mine" }.Select(c => h.First(c))));
            }
            check(combos.Count == 1920, "her combinations reached: " + combos.Count + " / 1920");

            // 7. The stage survives every event stream: 300 random runs, painting every step.
            int stageErrors = 0, paints = 0;
            string firstStageError = null;
            for (int sd = 1; sd <= 300; sd++)
            {
                try
                {
                    var g = new GameSession(data);
                    g.StartRun(sd);
                    var st = new LoveSurvival.Stage.StageModel(g, Art.Atlas);
                    var rp = new RandomPolicy(sd);
                    var np = new NullPainter();
                    int wk = 0, guard = 0;
                    while (guard++ < 500)
                    {
                        foreach (var e in g.DrainEvents()) st.OnEvent(e);
                        st.Tick(0.2f);
                        st.Paint(np, 0, 0, 400, 300);
                        paints++;
                        if (g.IsEnded) break;
                        if (g.AwaitingMinigame)
                        {
                            st.MinigameTap(); st.MinigameHold(0.7f); st.MinigameSnip(0.5f);
                            g.SubmitMinigame(rp.MinigameScore(g, g.PendingMinigameSpec));
                            continue;
                        }
                        if (g.State.Phase == Phase.Actions)
                        {
                            if (wk != g.State.Week) { wk = g.State.Week; rp.OnWeekStart(g); }
                            var a = rp.PickAction(g);
                            if (a == null || !g.DoAction(a.ActionId, a.OptionId)) g.EndActions();
                            continue;
                        }
                        g.Choose(rp.PickChoice(g));
                    }
                    for (int k = 0; k < 30; k++) { st.Tick(0.1f); st.Paint(np, 0, 0, 400, 300); }
                }
                catch (Exception ex)
                {
                    stageErrors++;
                    if (firstStageError == null) firstStageError = "seed " + sd + ": " + ex.GetType().Name + " " + ex.Message;
                }
            }
            check(stageErrors == 0, "stage: 300 random runs, " + paints + " paints, exceptions=" + stageErrors + (firstStageError != null ? " (" + firstStageError + ")" : ""));

            // 8. Every sprite the stage asked for exists in the manifest (and its PNG is on disk).
            var missingArt = Art.Atlas.Missing.ToList();
            var noPng = NullPainter.Used.Values.Where(sp => !File.Exists(Art.PngPath(sp))).Select(sp => sp.Id).ToList();
            check(missingArt.Count == 0 && noPng.Count == 0, "art: " + NullPainter.Used.Count + " sprites used, missing ids=" + missingArt.Count
                  + (missingArt.Count > 0 ? " (" + string.Join(", ", missingArt.Take(8)) + ")" : "") + ", missing png=" + noPng.Count);

            // 9b. Designated test scenes: every scene opens on its card, plays to its end with no ending judged,
            //     and a save taken on the open card continues exactly like the uninterrupted scene.
            foreach (var sc in data.Scenarios)
            {
                int bad = 0, saveBad = 0;
                string firstBad = null;
                for (int sd = 1; sd <= 300; sd++)
                {
                    var g = new GameSession(data);
                    g.StartScenario(sc.Id, sd);
                    var first = g.DrainEvents().FirstOrDefault(e => e.Type == GameEventType.CardShown);
                    var r = Runner.Play(data, sd, new RandomPolicy(sd), log: true, resume: g);
                    bool ok = first != null && first.Id == sc.Card && r.ScenarioEnded == sc.Id && r.Ending == null
                              && r.Warnings.Count == 0 && g.IsEnded && g.State.EndingId == null;
                    if (!ok) { bad++; if (firstBad == null) firstBad = "seed " + sd + (r.Warnings.Count > 0 ? ": " + r.Warnings[0] : ""); }

                    var a = new GameSession(data);
                    a.StartScenario(sc.Id, sd);
                    a.DrainEvents();   // both copies continue from the open card; only what follows is compared
                    string json = a.SaveJson();
                    var b = new GameSession(data);
                    b.LoadJson(json);
                    var ra = Runner.Play(data, sd, new RandomPolicy(sd + 7), log: true, resume: a);
                    var rb = Runner.Play(data, sd, new RandomPolicy(sd + 7), log: true, resume: b);
                    if (!ra.Log.SequenceEqual(rb.Log) || ra.ScenarioEnded != rb.ScenarioEnded) saveBad++;
                }
                check(bad == 0 && saveBad == 0, "scenario " + sc.Id + ": 300 seeds open on " + sc.Card + " and end without an ending, save/load identical"
                      + (bad > 0 ? " — " + bad + " bad (" + firstBad + ")" : "") + (saveBad > 0 ? " — save/load differs in " + saveBad : ""));
            }

            // 9c. The interview record (phone test) matches the run: one entry per decision, a tier on every perspective
            //     outcome, and it ends with the ending or the end of the test scene.
            {
                int recBad = 0;
                string recFirst = null;
                for (int sd = 1; sd <= 300; sd++)
                {
                    foreach (var scen in new string[] { null }.Concat(data.Scenarios.Select(x => x.Id)))
                    {
                        var rec = new LoveSurvival.Core.Analytics.RunRecord();
                        GameSession last = null;
                        var r = Runner.Play(data, sd, new RandomPolicy(sd), scenario: scen, onEvent: (g, e) => { last = g; rec.On(g, e); });
                        int decided = rec.Entries.Count(x => x.Choice >= 0);
                        int tiers = rec.Entries.Count(x => x.Tier != null);
                        string text = last != null ? rec.ToText(last) : "";
                        bool ok = decided == r.Choices.Count && tiers == r.Outcomes.Count
                                  && (scen == null ? rec.EndingId == r.Ending && text.Contains("엔딩: ") : rec.ScenarioEnded == scen && text.Contains("지정 장면 끝"))
                                  && !text.Contains("[tier.") && !text.Contains("[her.");
                        if (!ok) { recBad++; if (recFirst == null) recFirst = "seed " + sd + (scen != null ? " " + scen : "") + ": decided " + decided + "/" + r.Choices.Count + ", tiers " + tiers + "/" + r.Outcomes.Count; }
                    }
                }
                check(recBad == 0, "interview record: 300 runs + 300 per test scene match decisions, tiers and ending" + (recBad > 0 ? " — " + recBad + " bad (" + recFirst + ")" : ""));
            }

            // 9. Content packs: signature, app-version gate, version order, file hashes, delta download.
            string packProblem = ContentTests.SelfTest(FindDataDir());
            check(packProblem == null, "content packs: sign/verify, tamper, version gate, hashes, delta" + (packProblem != null ? " — " + packProblem : ""));

            Console.WriteLine(fails == 0 ? "selftest OK" : "selftest FAILED: " + fails);
            return fails == 0 ? 0 : 1;
        }

        // ------------------------------------------------------------ util

        static string Arg(string[] args, string name)
        {
            int i = Array.IndexOf(args, name);
            return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
        }

        static string FindDataDir()
        {
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (dir != null)
            {
                var p = Path.Combine(dir.FullName, "unity", "Assets", "StreamingAssets", "data");
                if (Directory.Exists(p)) return p;
                dir = dir.Parent;
            }
            return Path.Combine("..", "unity", "Assets", "StreamingAssets", "data");
        }

        static string Pct(double v) { return (v * 100).ToString("0.0").PadLeft(6) + "%"; }
        static string Bar(double v) { return new string('█', (int)Math.Round(v * 30)); }
    }
}
