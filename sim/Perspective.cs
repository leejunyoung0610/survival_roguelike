using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using LoveSurvival.Core;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace LoveSurvival.Sim
{
    /// <summary>
    /// Plays like SmartPolicy everywhere (same routines, actions, shopping, forecast habit — so runs stay comparable)
    /// and differs only on perspective cards (기획서 0-3):
    ///   always_her  — 늘 그녀에게 맞춤 (stance her)
    ///   always_keep — 늘 선약을 지킴 (stance keep)
    ///   history     — remembers what I did: expected value over the perspectives my own past makes likely
    ///                 (hidden traits unknown, no face reading). Same rule as SmartPolicy.
    ///   reader      — history + her profile learned during the run + the face cue on screen. Upper bound.
    ///   coin        — uniformly random on perspective cards. The baseline for "reading beats random".
    /// A card without the stance falls back to the history rule.
    /// </summary>
    /// <summary>A policy whose decisions can be replayed: snapshot and restore every random stream it draws from.</summary>
    public interface IReplayable
    {
        ulong[] SaveRng();
        void RestoreRng(ulong[] states);
    }

    public sealed class PerspectivePolicy : IPolicy, IReplayable
    {
        readonly SmartPolicy _base;
        readonly IRandom _r;
        readonly string _name;

        public PerspectivePolicy(int seed, string name)
        {
            _base = new SmartPolicy(seed, name);
            _r = new SeededRandom(SeededRandom.SeedFrom(seed ^ 0x0C01));
            _name = name;
        }

        public string Name { get { return _name; } }
        /// <summary>Whether this strategy may use the face cue (public). Everything else about the draw is hidden.</summary>
        public bool SeesFace { get { return _name == "reader"; } }
        public ulong[] SaveRng() { return new[] { _base.Rng.State, _r.State }; }
        public void RestoreRng(ulong[] st) { _base.Rng.State = st[0]; _r.State = st[1]; }
        public void OnWeekStart(GameSession s) { _base.OnWeekStart(s); }
        public ActionChoice PickAction(GameSession s) { return _base.PickAction(s); }
        public double MinigameScore(GameSession s, MinigameDef spec) { return _base.MinigameScore(s, spec); }

        public int PickChoice(GameSession s)
        {
            var inst = s.State.Current;
            if (inst.Mode == null) return _base.PickChoice(s);
            var card = s.CurrentCard;
            switch (_name)
            {
                case "always_her": return ByStance(s, card, "her") ?? _base.PickChoice(s);
                case "always_keep": return ByStance(s, card, "keep") ?? _base.PickChoice(s);
                case "coin": return _r.Pick(inst.Visible);
                case "reader":
                    s.PreviewKnowsHidden = true;
                    s.PreviewSeesFace = true;
                    try { return _base.PickChoice(s); }
                    finally { s.PreviewKnowsHidden = false; s.PreviewSeesFace = false; }
                default: return _base.PickChoice(s);
            }
        }

        static int? ByStance(GameSession s, CardDef card, string stance)
        {
            foreach (int i in s.State.Current.Visible)
                if (card.Choices[i].Stance == stance) return i;
            return null;
        }
    }

    /// <summary>
    /// Deliberately cheating strategy: reads the drawn perspective and takes the best outcome under it.
    /// Exists only so the leak check can prove it catches a cheat (mutation test).
    /// </summary>
    public sealed class PeekPolicy : IPolicy, IReplayable
    {
        readonly SmartPolicy _base;
        public PeekPolicy(int seed) { _base = new SmartPolicy(seed, "peek"); }
        public string Name { get { return "peek"; } }
        public ulong[] SaveRng() { return new[] { _base.Rng.State }; }
        public void RestoreRng(ulong[] st) { _base.Rng.State = st[0]; }
        public void OnWeekStart(GameSession s) { _base.OnWeekStart(s); }
        public ActionChoice PickAction(GameSession s) { return _base.PickAction(s); }
        public double MinigameScore(GameSession s, MinigameDef spec) { return _base.MinigameScore(s, spec); }
        public int PickChoice(GameSession s)
        {
            var inst = s.State.Current;
            if (inst.Mode == null) return _base.PickChoice(s);
            var card = s.CurrentCard;
            int best = inst.Visible[0];
            double bestV = double.MinValue;
            foreach (int i in inst.Visible)
            {
                var fx = s.ModeOutcomeFor(card.Choices[i], inst.Mode);
                double v = fx != null && fx["affection"] != null ? JsonUtil.AsDouble(fx["affection"]) : 0;
                if (v > bestV) { bestV = v; best = i; }
            }
            return best;
        }
    }

    /// <summary>
    /// Hidden-perspective leak check (기획서 0-3: the draw is hidden from the player). Wraps a strategy; at every
    /// perspective decision it swaps the drawn perspective for each other eligible one — with the same face when the
    /// strategy may read faces — and replays the decision with the same randomness. A different pick means the
    /// strategy used something the player cannot see. The run itself continues exactly as without the check.
    /// </summary>
    public sealed class LeakCheck : IPolicy
    {
        readonly IPolicy _p;
        readonly bool _sameFace;
        public int Decisions, Swaps, Leaks, Pinned;   // Pinned: no other eligible perspective to swap in (the cue fixes it)
        public string FirstLeak;

        public LeakCheck(IPolicy p, bool sameFace) { _p = p; _sameFace = sameFace; }
        public string Name { get { return _p.Name; } }
        public void OnWeekStart(GameSession s) { _p.OnWeekStart(s); }
        public ActionChoice PickAction(GameSession s) { return _p.PickAction(s); }
        public double MinigameScore(GameSession s, MinigameDef spec) { return _p.MinigameScore(s, spec); }

        public int PickChoice(GameSession s)
        {
            var inst = s.State.Current;
            if (inst.Mode == null) return _p.PickChoice(s);
            var r = (IReplayable)_p;
            var card = s.CurrentCard;
            string drawn = inst.Mode;
            var drawnDef = GameSession.FindMode(card, drawn);
            var snap = r.SaveRng();
            int pick = _p.PickChoice(s);
            var after = r.SaveRng();
            Decisions++;
            int before = Swaps;
            foreach (var m in card.Modes)
            {
                if (m.Id == drawn || s.ModeWeight(m) <= 0) continue;
                if (_sameFace && m.Face != drawnDef.Face) continue;
                inst.Mode = m.Id;
                r.RestoreRng(snap);
                int alt;
                try { alt = _p.PickChoice(s); }
                finally { inst.Mode = drawn; }
                Swaps++;
                if (alt != pick)
                {
                    Leaks++;
                    if (FirstLeak == null) FirstLeak = card.Id + ": " + drawn + "→" + m.Id + " 선택 " + (pick + 1) + "→" + (alt + 1);
                }
            }
            if (Swaps == before) Pinned++;
            r.RestoreRng(after);
            return pick;
        }
    }

    /// <summary>
    /// --modes: the 0-3 checks. Plays the five strategies on the same seeds and reports flips (a result tier other than
    /// the one that choice most often gives), turn rates, a hidden-perspective leak check (fails the run), and an
    /// exhaustive per-profile dominance table (warns): for each combination of the traits a card's perspectives read,
    /// every history that card can see (facts, impressions, flags, forecast, affection) — does one answer win in all?
    /// </summary>
    public static class ModesReport
    {
        static readonly string[] Strategies = { "coin", "always_her", "always_keep", "history", "reader" };
        static readonly Dictionary<string, int> TierRank = new Dictionary<string, int> { { "worse", -2 }, { "plain", 0 }, { "mend", 1 }, { "turn", 2 } };

        public static int Run(GameData data, int runs, int seed0, string jsonOut)
        {
            var report = new Dictionary<string, object>();
            var cards = data.Cards.Where(c => c.Modes != null && c.Modes.Count > 0).ToList();
            Console.WriteLine("관점 카드: " + string.Join(", ", cards.Select(c => c.Id + (c.Tier == "core" ? " (핵심)" : ""))));

            // ---- play
            var byStrategy = new Dictionary<string, List<RunResult>>();
            var leaks = new Dictionary<string, LeakCheck>();
            foreach (var p in Strategies)
            {
                var list = new List<RunResult>(runs);
                var total = new LeakCheck(null, false);
                for (int i = 0; i < runs; i++)
                {
                    var pol = new PerspectivePolicy(seed0 + i, p);
                    var lc = new LeakCheck(pol, pol.SeesFace);
                    list.Add(Runner.Play(data, seed0 + i, lc));
                    total.Decisions += lc.Decisions; total.Swaps += lc.Swaps; total.Leaks += lc.Leaks; total.Pinned += lc.Pinned;
                    if (total.FirstLeak == null) total.FirstLeak = lc.FirstLeak;
                }
                byStrategy[p] = list;
                leaks[p] = total;
            }
            // Mutation test: a strategy that peeks at the draw must be caught, or the leak check proves nothing.
            var peek = new LeakCheck(null, true);
            for (int i = 0; i < Math.Min(runs, 300); i++)
            {
                var lc = new LeakCheck(new PeekPolicy(seed0 + i), true);
                Runner.Play(data, seed0 + i, lc);
                peek.Decisions += lc.Decisions; peek.Swaps += lc.Swaps; peek.Leaks += lc.Leaks;
            }
            int warnings = byStrategy.Values.SelectMany(l => l).Sum(r => r.Warnings.Count);

            // ---- modal tier per card × choice, pooled over every strategy
            var all = byStrategy.Values.SelectMany(l => l).SelectMany(r => r.Outcomes).Select(Parse).ToList();
            var modal = all.GroupBy(o => o.Key).ToDictionary(g => g.Key,
                g => g.GroupBy(o => o.Tier).OrderByDescending(t => t.Count()).ThenBy(t => TierRank[t.Key]).First().Key);

            Console.WriteLine();
            Console.WriteLine("════════ 카드별 관점·결과 (전략 합산, 표본 " + runs + "판 × " + Strategies.Length + ") ════════");
            var cardReport = new Dictionary<string, object>();
            foreach (var c in cards)
            {
                var rows = all.Where(o => o.Card == c.Id).ToList();
                double appear = byStrategy.Values.SelectMany(l => l).Count(r => r.Cards.Contains(c.Id)) / (double)(runs * Strategies.Length);
                Console.WriteLine(c.Id + "  등장 " + Pct(appear) + "  결정 " + rows.Count);
                if (rows.Count == 0) continue;
                var modeShare = rows.GroupBy(o => o.Mode).OrderByDescending(g => g.Count()).ToDictionary(g => g.Key, g => g.Count() / (double)rows.Count);
                Console.WriteLine("  관점  " + string.Join("  ", modeShare.Select(kv => kv.Key + " " + Pct(kv.Value))));
                var perChoice = new Dictionary<string, object>();
                foreach (var g in rows.GroupBy(o => o.Choice).OrderBy(g => g.Key))
                {
                    var tiers = g.GroupBy(o => o.Tier).ToDictionary(t => t.Key, t => t.Count() / (double)g.Count());
                    string label = Short(data, c, g.Key);
                    Console.WriteLine("  " + (g.Key + 1) + ". " + label.PadRight(22) + " 최빈 " + modal[c.Id + "#" + g.Key].PadRight(6)
                                      + string.Join(" ", new[] { "worse", "mend", "turn", "plain" }.Select(t => t + " " + Pct(tiers.ContainsKey(t) ? tiers[t] : 0))));
                    perChoice[(g.Key + 1).ToString()] = new { modal = modal[c.Id + "#" + g.Key], tiers };
                }
                cardReport[c.Id] = new { appear, modes = modeShare, choices = perChoice };
            }
            report["cards"] = cardReport;

            // ---- per-strategy flips and turn rate
            Console.WriteLine();
            Console.WriteLine("════════ 전략별 (같은 시드 " + runs + "판) ════════");
            Console.WriteLine("  " + "전략".PadRight(12) + "뒤집힘/판".PadLeft(10) + "반전율".PadLeft(9) + "악화율".PadLeft(9) + "관점결정/판".PadLeft(12) + "사귐".PadLeft(8) + "평균호감".PadLeft(10));
            var stratReport = new Dictionary<string, object>();
            var turnRate = new Dictionary<string, double>();
            var flipRate = new Dictionary<string, double>();
            foreach (var p in Strategies)
            {
                var rs = byStrategy[p];
                var outs = rs.SelectMany(r => r.Outcomes).Select(Parse).ToList();
                double flips = rs.Average(r => r.Outcomes.Select(Parse).Count(o => o.Tier != modal[o.Key]));
                double turn = outs.Count == 0 ? 0 : outs.Count(o => o.Tier == "turn") / (double)outs.Count;
                double worse = outs.Count == 0 ? 0 : outs.Count(o => o.Tier == "worse") / (double)outs.Count;
                double decisions = rs.Average(r => r.Outcomes.Count);
                double dating = rs.Count(r => r.Ending != null && r.Ending.StartsWith("dating_")) / (double)rs.Count;
                double aff = rs.Average(r => r.Stats["affection"]);
                Console.WriteLine("  " + p.PadRight(12) + flips.ToString("0.00").PadLeft(10) + Pct(turn).PadLeft(9) + Pct(worse).PadLeft(9)
                                  + decisions.ToString("0.00").PadLeft(12) + Pct(dating).PadLeft(8) + aff.ToString("0.0").PadLeft(10));
                turnRate[p] = turn;
                flipRate[p] = flips;
                stratReport[p] = new { flipsPerRun = flips, turnRate = turn, worseRate = worse, decisionsPerRun = decisions, datingRate = dating, affection = aff };
            }
            report["strategies"] = stratReport;

            double ratio = turnRate["coin"] > 0 ? turnRate["reader"] / turnRate["coin"] : 0;
            double hRatio = turnRate["coin"] > 0 ? turnRate["history"] / turnRate["coin"] : 0;
            Console.WriteLine();
            Console.WriteLine("튜닝 목표 (첫 빌드, 통과 기준 아님 — 기획서 0-3)");
            Console.WriteLine("  뒤집힘 판당 1~2회: history " + flipRate["history"].ToString("0.00") + Mark(flipRate["history"] >= 1 && flipRate["history"] <= 2));
            Console.WriteLine("  읽는 전략 반전율 ≥ 무작위 × 1.5 이고 ≤ 60%: reader " + Pct(turnRate["reader"]) + " / coin " + Pct(turnRate["coin"])
                              + " = ×" + ratio.ToString("0.00") + Mark(ratio >= 1.5 && turnRate["reader"] <= 0.6));
            Console.WriteLine("  (참고) 기억만 하는 전략: history " + Pct(turnRate["history"]) + " = ×" + hRatio.ToString("0.00"));
            report["targets"] = new { readerOverCoin = ratio, historyOverCoin = hRatio };

            // ---- hidden-perspective leak check (a failure, unlike the tuning targets)
            Console.WriteLine();
            Console.WriteLine("숨은 관점 누출 검사 (뽑힌 관점을 바꿔 끼워도 선택이 같아야 한다. reader는 같은 표정끼리만 바꿈)");
            int leakTotal = 0;
            foreach (var p in Strategies)
            {
                var l = leaks[p];
                leakTotal += l.Leaks;
                Console.WriteLine("  " + p.PadRight(12) + "결정 " + l.Decisions + " · 바꿔 끼움 " + l.Swaps + " · 누출 " + l.Leaks
                                  + (p == "reader" ? " · 표정만으로 관점이 하나로 정해진 결정 " + l.Pinned + " (" + Pct(l.Decisions > 0 ? l.Pinned / (double)l.Decisions : 0) + ")" : "")
                                  + (l.FirstLeak != null ? "  (예: " + l.FirstLeak + ")" : ""));
            }
            bool caught = peek.Leaks > 0;
            Console.WriteLine("  검사 자체 확인: 관점을 몰래 읽는 전략(peek)은 " + peek.Swaps + "번 중 " + peek.Leaks + "번 잡힘" + (caught ? "  ✓" : "  ✗ 검사가 누출을 못 잡음"));
            Console.WriteLine(leakTotal == 0 && caught ? "✓ 숨은 관점 누출 0" : "✗ 숨은 관점 누출 검사 실패");
            report["leaks"] = Strategies.ToDictionary(p => p, p => new { leaks[p].Decisions, leaks[p].Swaps, leaks[p].Leaks, leaks[p].Pinned });
            report["leakCheckCatchesPeek"] = new { peek.Swaps, peek.Leaks };

            // ---- exhaustive dominance per profile × history
            Console.WriteLine();
            Console.WriteLine("════════ 프로필별 지배 검사 (이력을 바꿔 봐도 한 답이 늘 이기나) ════════");
            var dom = new Dictionary<string, object>();
            int flagged = 0;
            foreach (var c in cards)
            {
                var r = Dominance(data, c);
                dom[c.Id] = r.Json;
                flagged += r.HerFlagged;
                foreach (var line in r.Lines) Console.WriteLine(line);
            }
            report["dominance"] = dom;

            if (jsonOut != null)
            {
                File.WriteAllText(jsonOut, JsonConvert.SerializeObject(report, Formatting.Indented));
                Console.WriteLine("\nreport → " + jsonOut);
            }
            Console.WriteLine(warnings == 0 ? "\nwarnings: 0" : "\nWARNINGS: " + warnings);
            // Dominance is a warning: a character may consistently welcome being accommodated (허용한 캐릭터 차이).
            // When it fires, change the histories that should matter for that profile and let a person decide.
            if (flagged > 0) Console.WriteLine("⚠ 경고: '늘 맞춤'이 모든 이력에서 이기는 프로필 " + flagged + "개 — 그 프로필에서 중요해야 할 이력을 바꿔 보고 사람이 판단");
            else Console.WriteLine("✓ '늘 맞춤'이 모든 이력에서 이기는 프로필 없음");
            if (warnings > 0) return 1;
            if (leakTotal > 0 || !caught) return 4;
            return 0;
        }

        sealed class Rec { public string Card, Mode, Tier, Key; public int Choice; }

        static Rec Parse(string s)
        {
            // cardId#choice:mode:tier
            int h = s.IndexOf('#');
            var rest = s.Substring(h + 1).Split(':');
            var r = new Rec { Card = s.Substring(0, h), Choice = int.Parse(rest[0]), Mode = rest[1], Tier = rest[2] };
            r.Key = r.Card + "#" + r.Choice;
            return r;
        }

        // ------------------------------------------------------------------ dominance

        sealed class DomResult
        {
            public List<string> Lines = new List<string>();
            public object Json;
            public int HerFlagged;
        }

        sealed class Axis
        {
            public string Name;
            public List<string> Values;
            public Action<GameState, string> Set;
        }

        static DomResult Dominance(GameData data, CardDef card)
        {
            var res = new DomResult();
            var s = new GameSession(data);
            s.StartRun(1);
            var st = s.State;

            // What does this card read? Scan perspectives, outcome branches and choice conditions.
            var her = new SortedSet<string>();
            var facts = new SortedSet<string>();
            var imps = new SortedSet<string>();
            var flags = new SortedSet<string>();
            bool weather = false, affection = false;
            Action<JToken> scan = null;
            scan = t =>
            {
                if (t == null) return;
                var o = t as JObject;
                if (o != null)
                {
                    JToken v;
                    if (o.TryGetValue("her", out v) && v.Type == JTokenType.String) her.Add((string)v);
                    if (o.TryGetValue("fact", out v) && v.Type == JTokenType.String && o.Properties().Count() <= 2) facts.Add((string)v);
                    if (o.TryGetValue("impression", out v) && v.Type == JTokenType.String && o.Properties().Count() <= 2) imps.Add((string)v);
                    if ((o.TryGetValue("flag", out v) || o.TryGetValue("notFlag", out v)) && v.Type == JTokenType.String) flags.Add((string)v);
                    if (o.TryGetValue("weather", out v)) weather = true;
                    if (o.TryGetValue("stat", out v) && (string)v == "affection") affection = true;
                    foreach (var p in o.Properties()) scan(p.Value);
                    return;
                }
                var a = t as JArray;
                if (a != null) foreach (var x in a) scan(x);
            };
            foreach (var m in card.Modes) { scan(m.Requires); if (m.Mods != null) foreach (var md in m.Mods) scan(md.If); }
            foreach (var ch in card.Choices)
            {
                scan(ch.Requires);
                if (ch.ByMode != null) foreach (var kv in ch.ByMode) if (kv.Value is JArray) foreach (var b in (JArray)kv.Value) scan(b["if"]);
            }
            // Facts a choice writes are counted by ModeOutcomeFor; they are not "history".

            var profile = her.Select(cat => new Axis
            {
                Name = cat,
                Values = data.HerGen.Elements[cat].Select(e => e.Id).ToList(),
                Set = (g, v) => g.Her.Elements[cat] = new List<string> { v },
            }).ToList();
            var history = new List<Axis>();
            foreach (var f in facts)
                history.Add(new Axis { Name = "fact." + f, Values = new List<string> { "0", "1", "2" }, Set = (g, v) => g.Counters["fact." + f] = int.Parse(v) });
            foreach (var f in imps)
                history.Add(new Axis { Name = "imp." + f, Values = new List<string> { "0", "1" }, Set = (g, v) => g.Counters["imp." + f] = int.Parse(v) });
            foreach (var f in flags)
                history.Add(new Axis { Name = "flag." + f, Values = new List<string> { "0", "1" }, Set = (g, v) => { if (v == "1") g.Flags.Add(f); else g.Flags.Remove(f); } });
            if (weather)
            {
                history.Add(new Axis { Name = "예보확인", Values = new List<string> { "0", "1" }, Set = (g, v) => g.ForecastChecked = v == "1" });
                history.Add(new Axis { Name = "강수확률", Values = new List<string> { "10", "30", "60" }, Set = (g, v) => { g.RainChance = int.Parse(v); g.Rain = true; } });
            }
            if (affection)
                history.Add(new Axis { Name = "호감", Values = new List<string> { "30", "60" }, Set = (g, v) => g.Stats["affection"] = int.Parse(v) });

            // Strategy-level check (the 0-3 criterion is about strategies, not choice slots): in each history the
            // strategy plays the first visible choice with its stance. It "always wins" for a profile when that pick is
            // among the best in every history where it has a pick.
            string[] stances = { "her", "keep", "own" };
            int nProfiles = 0;
            var always = stances.ToDictionary(x => x, x => 0);
            var present = stances.ToDictionary(x => x, x => false);
            var examples = new List<string>();
            var neverBest = new HashSet<int>(Enumerable.Range(0, card.Choices.Count));
            var histories = Combos(history).ToList();
            foreach (var pv in Combos(profile))
            {
                nProfiles++;
                for (int k = 0; k < profile.Count; k++) profile[k].Set(st, pv[k]);
                var wins = stances.ToDictionary(x => x, x => 0);
                var plays = stances.ToDictionary(x => x, x => 0);
                foreach (var hv in histories)
                {
                    for (int k = 0; k < history.Count; k++) history[k].Set(st, hv[k]);
                    var vis = new List<int>();
                    var best = BestChoices(s, card, vis);
                    foreach (int i in best) neverBest.Remove(i);
                    foreach (var stance in stances)
                    {
                        if (!vis.Any(i => card.Choices[i].Stance == stance)) continue;
                        int pick = vis.First(i => card.Choices[i].Stance == stance);
                        present[stance] = true;
                        plays[stance]++;
                        if (best.Contains(pick)) wins[stance]++;
                    }
                }
                foreach (var stance in stances)
                {
                    if (plays[stance] == 0 || wins[stance] < plays[stance]) continue;
                    always[stance]++;
                    if (stance == "her" && examples.Count < 3) examples.Add(string.Join(", ", profile.Select((a, k) => a.Name + "=" + pv[k])));
                }
            }

            res.Lines.Add(card.Id + "  프로필 " + nProfiles + " (" + (profile.Count == 0 ? "성향 무관" : string.Join("×", profile.Select(a => a.Name))) + ")"
                          + " × 이력 " + histories.Count + " (" + (history.Count == 0 ? "없음" : string.Join("×", history.Select(a => a.Name))) + ")");
            foreach (var stance in stances)
            {
                if (!present[stance]) continue;
                res.Lines.Add("  늘 " + stance.PadRight(5) + " 모든 이력에서 최선인 프로필 " + always[stance] + "/" + nProfiles
                              + (stance == "her" && always[stance] > 0 ? "  ← 수정 대상 (늘 맞춤이 계속 이김)" : ""));
            }
            foreach (int i in neverBest.OrderBy(i => i))
                res.Lines.Add("  " + (i + 1) + ". " + Short(data, card, i) + " — 어떤 프로필·이력에서도 최선이 아님");
            foreach (var e in examples) res.Lines.Add("    예: " + e);
            res.HerFlagged = always["her"];
            res.Json = new { profiles = nProfiles, histories = histories.Count, profileAxes = profile.Select(a => a.Name), historyAxes = history.Select(a => a.Name),
                             alwaysBest = always, neverBest = neverBest.Select(i => i + 1) };
            return res;
        }

        /// <summary>Best visible choices by expected value over the true perspective weights (the designer's view).</summary>
        static HashSet<int> BestChoices(GameSession s, CardDef card, List<int> vis)
        {
            var st = s.State;
            for (int i = 0; i < card.Choices.Count; i++) if (Conditions.Eval(card.Choices[i].Requires, st)) vis.Add(i);
            var beliefs = s.ModeBeliefs(card, true, null);
            var result = new HashSet<int>();
            if (beliefs.Count == 0 || vis.Count == 0) return result;
            var val = new Dictionary<int, double>();
            foreach (int i in vis)
            {
                var ch = card.Choices[i];
                double v = Value(ch.Effects);
                foreach (var b in beliefs) v += b.P * Value(s.ModeOutcomeFor(ch, b.Mode.Id));
                val[i] = v;
            }
            double max = val.Values.Max();
            foreach (var kv in val) if (kv.Value >= max - 1e-9) result.Add(kv.Key);
            return result;
        }

        static double Value(JObject fx)
        {
            if (fx == null) return 0;
            Func<string, double> n = k => fx[k] != null && fx[k].Type != JTokenType.Object ? JsonUtil.AsDouble(fx[k]) : 0;
            return n("affection") - 0.35 * n("stress") + n("money") / 25000.0 + 0.1 * n("stamina");
        }

        static IEnumerable<string[]> Combos(List<Axis> axes)
        {
            if (axes.Count == 0) { yield return new string[0]; yield break; }
            var idx = new int[axes.Count];
            while (true)
            {
                yield return axes.Select((a, k) => a.Values[idx[k]]).ToArray();
                int j = axes.Count - 1;
                while (j >= 0 && ++idx[j] == axes[j].Values.Count) { idx[j] = 0; j--; }
                if (j < 0) yield break;
            }
        }

        static string Short(GameData data, CardDef c, int i)
        {
            string t = data.Strings.Raw(c.Choices[i].Label).Replace("\"", "");
            return t.Length > 20 ? t.Substring(0, 19) + "…" : t;
        }

        static string Pct(double x) { return (x * 100).ToString("0.0") + "%"; }
        static string Mark(bool ok) { return ok ? "  ✓" : "  ✗ (튜닝)"; }
    }
}
