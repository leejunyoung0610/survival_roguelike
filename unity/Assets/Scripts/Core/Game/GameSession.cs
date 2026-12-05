using System;
using System.Collections.Generic;
using Newtonsoft.Json;

namespace LoveSurvival.Core
{
    /// <summary>
    /// One run of the game. Pure C#: the Unity view and the balance simulator drive the same object.
    ///
    /// Week loop:
    ///   BeginWeek → [Actions phase: DoAction ×N, Buy, SetRoutine] → EndActions
    ///   → [Cards phase: Choose (→ SubmitMinigame when a minigame is pending) until the director runs dry]
    ///   → EndWeek (allowance, fixed cost, routines, passives, endings) → next week / Ended
    ///
    /// All side effects are reported as GameEvents; call DrainEvents() after each call.
    /// </summary>
    public sealed partial class GameSession
    {
        public readonly GameData Data;
        public readonly CardDirector Director = new CardDirector();
        public GameState State { get; private set; }
        public IRandom Rng { get; private set; }

        readonly List<GameEvent> _events = new List<GameEvent>();

        // Set during one resolution, consumed when it completes (never persisted across calls).
        string _pendingEnding;
        bool _pendingFinalCheck;

        public GameSession(GameData data)
        {
            if (data == null) throw new ArgumentNullException("data");
            Data = data;
        }

        public bool IsEnded { get { return State != null && State.Phase == Phase.Ended; } }
        public bool AwaitingMinigame { get { return State != null && State.Pending != null; } }
        public HerProfile Her { get { return State.Her; } }

        // ------------------------------------------------------------ run

        public void StartRun(int seed)
        {
            InitRun(seed);
            BeginWeek(1);
        }

        /// <summary>Fresh state for a seed: start stats, routines, a newly generated her. Emits RunStarted.</summary>
        void InitRun(int seed)
        {
            Rng = new SeededRandom(SeededRandom.SeedFrom(seed));
            var s = new GameState { Seed = seed };
            State = s;
            var cfg = Data.Config;

            foreach (var kv in cfg.StartStats) s.Stats[kv.Key] = kv.Value;
            s.Stage = cfg.StartStage;
            s.Tension = cfg.Tension.Start;
            foreach (var r in Data.RoutineList)
            {
                if (!string.IsNullOrEmpty(r.Default)) s.Routines[r.Id] = r.Default;
            }
            s.Her = HerGenerator.Generate(Data, Rng);

            Emit(new GameEvent { Type = GameEventType.RunStarted, Id = s.Her.Name, TextKey = "intro.text" });
        }

        void BeginWeek(int week)
        {
            var s = State;
            var cfg = Data.Config;
            s.Week = week;
            s.Flags.Remove("dated_this_week");
            s.ActionsThisWeek.Clear();
            s.ActionsLeft = cfg.ActionsPerWeek;
            s.CardSlotsLeft = cfg.CardsPerWeek;
            s.CardsThisWeek = 0;
            s.BeatRollsThisWeek.Clear();
            RollWeather();
            UpdateStage();
            s.Phase = Phase.Actions;
            Emit(new GameEvent { Type = GameEventType.WeekStarted, New = week, Id = s.Stage });
        }

        void RollWeather()
        {
            var s = State;
            var w = Data.Config.Weather;
            s.ForecastChecked = false;
            s.Umbrella = false;
            s.RainChance = 0;
            s.Rain = false;
            if (w == null || w.Chances == null || w.Chances.Length == 0) return;
            var weights = new List<double>();
            for (int i = 0; i < w.Chances.Length; i++) weights.Add(w.ChanceWeights != null && i < w.ChanceWeights.Length ? w.ChanceWeights[i] : 1);
            int k = Rng.WeightedIndex(weights);
            s.RainChance = w.Chances[k < 0 ? 0 : k];
            s.Rain = Rng.Chance(s.RainChance / 100.0);
        }

        /// <summary>
        /// The player looks at this week's forecast (a tap on the weather widget). Only this unlocks "I checked, it said 10%"
        /// lines. takeUmbrella packs an umbrella for the week (costs a little stamina).
        /// </summary>
        public void CheckForecast(bool takeUmbrella)
        {
            if (State == null || State.Phase == Phase.Ended || State.Phase == Phase.NotStarted) return;
            State.ForecastChecked = true;
            if (takeUmbrella && !State.Umbrella)
            {
                State.Umbrella = true;
                ApplyStatDelta("stamina", -Data.Config.Weather.UmbrellaStamina, ApplyOpts.Plain("umbrella"));
            }
            Emit(new GameEvent { Type = GameEventType.Forecast, New = State.RainChance, Extra = State.Umbrella ? "umbrella" : null });
        }

        void UpdateStage()
        {
            // Week-ranged stages from config. Story-driven transitions (e.g. dating_start) will set Stage directly later.
            foreach (var st in Data.Config.Stages)
            {
                if (st.Weeks != null && st.Weeks.Length == 2 && State.Week >= st.Weeks[0] && State.Week <= st.Weeks[1])
                {
                    State.Stage = st.Id;
                    return;
                }
            }
        }

        /// <summary>Ends the action phase and starts drawing this week's cards.</summary>
        public void EndActions()
        {
            RequirePhase(Phase.Actions);
            RequireNoMinigame();
            State.Phase = Phase.Cards;
            AdvanceCards();
        }

        void EndWeek()
        {
            var s = State;
            var cfg = Data.Config;
            Emit(new GameEvent { Type = GameEventType.WeekEnding, New = s.Week });

            var plain = ApplyOpts.Plain("weekly");
            ApplyStatDelta("money", cfg.Weekly.Allowance, plain);
            ApplyStatDelta("money", cfg.Weekly.FixedCost, plain);
            ApplyStatDelta("stamina", cfg.Weekly.StaminaRecovery, plain);
            ApplyEffects(cfg.Weekly.Effects, plain);

            foreach (var r in Data.RoutineList)
            {
                var opt = CurrentRoutineOption(r.Id);
                if (opt == null) continue;
                ApplyEffects(opt.Weekly, ApplyOpts.Plain("routine:" + r.Id));
                ApplyEffects(HerModsFor(opt.HerMods), ApplyOpts.Plain("routine:" + r.Id));
            }

            foreach (var it in Data.ItemList)
            {
                if (it.Weekly != null && s.ItemCount(it.Id) > 0) ApplyEffects(it.Weekly, ApplyOpts.Plain("item:" + it.Id));
            }

            if (s.Stat("money") < 0) s.Counters["broke_weeks"] = s.Counter("broke_weeks") + 1;
            else s.Counters["broke_weeks"] = 0;

            Emit(new GameEvent { Type = GameEventType.WeekEnded, New = s.Week });

            if (ResolvePendingEnding()) return;
            if (CheckInstantEndings()) return;
            if (s.Week >= cfg.Weeks)
            {
                RunFinalEndings();
                return;
            }
            BeginWeek(s.Week + 1);
        }

        // ------------------------------------------------------------ endings

        bool ResolvePendingEnding()
        {
            if (_pendingEnding != null)
            {
                string id = _pendingEnding;
                _pendingEnding = null;
                _pendingFinalCheck = false;
                EndRun(id);
                return true;
            }
            if (_pendingFinalCheck)
            {
                _pendingFinalCheck = false;
                RunFinalEndings();
                return true;
            }
            return false;
        }

        bool CheckInstantEndings()
        {
            foreach (var e in Data.Endings)
            {
                if (e.Kind != "instant") continue;
                if (Conditions.Eval(e.When, State))
                {
                    EndRun(e.Id);
                    return true;
                }
            }
            return false;
        }

        void RunFinalEndings()
        {
            foreach (var e in Data.Endings)
            {
                if (e.Kind != "final") continue;
                if (e.When == null || Conditions.Eval(e.When, State))
                {
                    EndRun(e.Id);
                    return;
                }
            }
            EndRun("friend_zone");
        }

        void EndRun(string endingId)
        {
            State.EndingId = endingId;
            State.Phase = Phase.Ended;
            State.Current = null;
            State.Pending = null;
            Emit(new GameEvent { Type = GameEventType.Ending, Id = endingId });
        }

        // ------------------------------------------------------------ events

        public List<GameEvent> DrainEvents()
        {
            var copy = new List<GameEvent>(_events);
            _events.Clear();
            return copy;
        }

        void Emit(GameEvent e)
        {
            if (e.Text == null) e.Text = FormatEventText(e);
            _events.Add(e);
            string h = HapticFor(e);
            if (h != null) _events.Add(new GameEvent { Type = GameEventType.Haptic, Id = h });
        }

        string HapticFor(GameEvent e)
        {
            var hp = Data.Haptics;
            if (hp == null) return null;
            string key = null;
            switch (e.Type)
            {
                case GameEventType.Roll:
                    switch (e.Roll.Outcome)
                    {
                        case RollOutcome.Crit: key = "roll.crit"; break;
                        case RollOutcome.Success: key = "roll.success"; break;
                        case RollOutcome.Fail: key = "roll.fail"; break;
                        default: key = "roll.critfail"; break;
                    }
                    break;
                case GameEventType.StatChanged:
                    if (e.Id == "affection")
                    {
                        int up = Threshold("affectionUp", 3), down = Threshold("affectionDown", -3), big = Threshold("affectionDownBig", -6);
                        if (e.Delta <= big) key = "stat.affection.down_big";
                        else if (e.Delta <= down) key = "stat.affection.down";
                        else if (e.Delta >= up) key = "stat.affection.up";
                    }
                    else if (e.Id == "money" && e.Delta < 0) key = "stat.money.down";
                    break;
                case GameEventType.MineHit: key = "mine"; break;
                case GameEventType.LoveHit: key = "love"; break;
                case GameEventType.Ending: key = "ending"; break;
                case GameEventType.MinigameResult: key = e.Score >= 0 && e.Extra == "ok" ? "minigame.success" : "minigame.fail"; break;
                case GameEventType.Fx:
                    return hp.Patterns.ContainsKey(e.Id) ? e.Id : null;
            }
            if (key == null) return null;
            string name;
            return hp.Auto.TryGetValue(key, out name) ? name : null;
        }

        string FormatEventText(GameEvent e)
        {
            switch (e.Type)
            {
                case GameEventType.CardShown:
                    return CurrentCardText();
                case GameEventType.Reply:
                case GameEventType.RunStarted:
                    return e.TextKey != null ? Text(e.TextKey) : null;
                case GameEventType.MineHit:
                    return Strings.Expand(Data.Strings.Raw("mine.hit"), n => n == "mine" ? Data.Strings.Raw("her.mine." + e.Id) : ResolveToken(n));
                case GameEventType.LoveHit:
                    return Strings.Expand(Data.Strings.Raw("love.hit"), n => n == "love" ? Data.Strings.Raw("her.love." + e.Id) : ResolveToken(n));
                case GameEventType.Ending:
                {
                    EndingDef end;
                    return Data.EndingMap.TryGetValue(e.Id, out end) ? Text(end.Title) : e.Id;
                }
            }
            return null;
        }

        int Threshold(string key, int fallback)
        {
            int v;
            return Data.Haptics.Thresholds != null && Data.Haptics.Thresholds.TryGetValue(key, out v) ? v : fallback;
        }

        void Warn(string msg)
        {
            Emit(new GameEvent { Type = GameEventType.Warning, Extra = msg });
        }

        // ------------------------------------------------------------ save / load

        static readonly JsonSerializerSettings SaveSettings = new JsonSerializerSettings
        {
            ObjectCreationHandling = ObjectCreationHandling.Replace,
        };

        public string SaveJson()
        {
            State.RngState = Rng.State;
            return JsonConvert.SerializeObject(State, SaveSettings);
        }

        public void LoadJson(string json)
        {
            var s = JsonConvert.DeserializeObject<GameState>(json, SaveSettings);
            if (s == null) throw new InvalidOperationException("empty save");
            State = s;
            Rng = new SeededRandom(1) { State = s.RngState };
            FillMissingLooks();
            _events.Clear();
            _pendingEnding = null;
            _pendingFinalCheck = false;
        }

        /// <summary>
        /// A save made before a look part existed has no value for it. "preset" (the real character art, b6ed1dc) is the
        /// case that bit: a 2026-12-03 save loaded in the editor kept drawing her from placeholder parts.
        /// Missing parts are picked from the run seed with an RNG of their own, so the game's RNG state, replays and
        /// save/load equality are untouched, and loading the same save twice gives the same look.
        /// </summary>
        void FillMissingLooks()
        {
            var her = State.Her;
            if (her == null || Data.HerGen == null) return;
            var parts = new List<string>(Data.HerGen.Looks.Keys);
            parts.Sort(StringComparer.Ordinal);
            foreach (var part in parts)
            {
                var variants = Data.HerGen.Looks[part];
                if (variants.Count == 0 || her.Look.ContainsKey(part)) continue;
                var rng = new SeededRandom(StableHash((ulong)(uint)State.Seed, part));
                her.Look[part] = rng.Pick(variants);
            }
        }

        /// <summary>FNV-1a over the seed and the part name (string.GetHashCode differs between runs on .NET).</summary>
        static ulong StableHash(ulong seed, string text)
        {
            ulong h = 14695981039346656037UL ^ seed;
            foreach (char c in text)
            {
                h ^= c;
                h *= 1099511628211UL;
            }
            return h;
        }

        // ------------------------------------------------------------ guards

        void RequirePhase(Phase p)
        {
            if (State == null) throw new InvalidOperationException("StartRun first");
            if (State.Phase != p) throw new InvalidOperationException("expected phase " + p + " but was " + State.Phase);
        }

        void RequireNoMinigame()
        {
            if (State.Pending != null) throw new InvalidOperationException("a minigame result is pending (SubmitMinigame)");
        }
    }
}
