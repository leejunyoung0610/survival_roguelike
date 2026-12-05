using System;
using System.Collections.Generic;
using LoveSurvival.Core;
using LoveSurvival.Core.Analytics;
using LoveSurvival.Stage;
using UnityEngine;

namespace LoveSurvival.UnityView
{
    /// <summary>
    /// Playable IMGUI front-end for the vertical slice (portrait phones, editor, desktop): Korean UI fonts and a
    /// pastel skin (UiSkin), the sprite stage (StageModel + ImguiPainter) above the cards. It reads the session only
    /// through public APIs and events, exactly like a final uGUI/UI Toolkit view would.
    /// </summary>
    public sealed class DebugPlayUI : MonoBehaviour
    {
        const float VirtualWidth = 420f;
        /// <summary>Minimum virtual height: on wide screens (Steam, editor) the UI shrinks to a centered phone-shaped column.</summary>
        const float MinVirtualHeight = 740f;

        sealed class Page
        {
            public string Title;
            public readonly List<string> Lines = new List<string>();
            public readonly List<string> DeltaOrder = new List<string>();
            public readonly Dictionary<string, int> Deltas = new Dictionary<string, int>();
            public bool IsEnding;
            public bool HasContent { get { return Lines.Count > 0 || Deltas.Count > 0 || IsEnding; } }
        }

        enum Tab { Main, Routines, Shop, Her, Log }

        GameBootstrap _boot;
        readonly Queue<Page> _pages = new Queue<Page>();
        Page _collecting;
        readonly List<string> _log = new List<string>();
        readonly HashSet<string> _discovered = new HashSet<string>();
        Tab _tab = Tab.Main;
        string _expanded;
        Vector2 _scroll;
        bool _showOdds;
        bool _showHidden;

        /// <summary>
        /// Odds, hidden traits and save/load are for the developer. A tester who taps 숨김 정보 sees the hidden perspective
        /// before choosing, and 불러오기 undoes a choice they regret — both spoil the phone-test questions (현황 탭).
        /// Shown in the editor and in Development builds (LoveSurvival ▸ Android 개발 APK); a tester APK has none of them.
        /// </summary>
        static bool DevControls { get { return UnityEngine.Debug.isDebugBuild; } }
        MinigameRunner _minigame;
        int _lastSeed;
        StageModel _stage;
        readonly ImguiPainter _painter = new ImguiPainter();

        /// <summary>The theatre above the cards (hero, her, place, reactions).</summary>
        public StageModel Stage { get { return _stage; } }

        GUIStyle _title, _body, _small, _button, _choice, _bubble, _tag;
        UiSkin _skin;
        bool _styled;
        float _headerH = 112f;

        static ArtAtlas _art;

        /// <summary>
        /// Sprite manifests, loaded once: Resources/Art/sprites.json (placeholder art, in the public repo) and, when
        /// present, Resources/ArtPrivate/sprites.json (the real character art, git-ignored — tools/art/import_private.py).
        /// </summary>
        static ArtAtlas Art
        {
            get
            {
                if (_art != null) return _art;
                var json = Resources.Load<TextAsset>("Art/sprites");
                if (json == null) Debug.LogError("[Stage] Resources/Art/sprites.json missing — run tools/art/build_art.py");
                var priv = Resources.Load<TextAsset>("ArtPrivate/sprites");
                _art = ArtAtlas.FromJson(json != null ? json.text : "{}", priv != null ? priv.text : null);
                return _art;
            }
        }

        // ------------------------------------------------------------ lifecycle

        void OnEnable()
        {
            _boot = GetComponent<GameBootstrap>();
            if (_boot == null) _boot = GameBootstrap.Instance;
            if (_boot != null)
            {
                _boot.OnGameEvent += OnGameEvent;
                _boot.OnRunStarted += OnRunStarted;
            }
        }

        void OnDisable()
        {
            if (_boot != null)
            {
                _boot.OnGameEvent -= OnGameEvent;
                _boot.OnRunStarted -= OnRunStarted;
            }
        }

        void OnRunStarted()
        {
            // New runs reset the record again on their RunStarted event; a resumed save keeps it marked partial.
            _record.Reset();
            _record.Partial = true;
            _recordPath = null;
            _recordShown = false;
            _pages.Clear();
            _log.Clear();
            _discovered.Clear();
            _collecting = null;
            _minigame = null;
            _tab = Tab.Main;
            _lastSeed = _boot.Session.State.Seed;
            _stage = new StageModel(_boot.Session, Art);
            // A save taken mid-minigame (app backgrounded) resumes into that minigame instead of a dead card.
            if (_boot.Session.AwaitingMinigame) StartMinigame(_boot.Session.PendingMinigameSpec);
        }

        GameSession S { get { return _boot != null ? _boot.Session : null; } }

        // ------------------------------------------------------------ phone test: interview record + test scenes

        readonly RunRecord _record = new RunRecord();
        string _recordPath;
        bool _recordShown;

        /// <summary>Writes the record to the app's files folder (Android: Android/data/&lt;package&gt;/files/test_records).</summary>
        string SaveRecord(GameSession s)
        {
            try
            {
                string dir = System.IO.Path.Combine(Application.persistentDataPath, "test_records");
                System.IO.Directory.CreateDirectory(dir);
                string name = DateTime.Now.ToString("yyyyMMdd_HHmmss") + "_" + (s.State.Scenario ?? "run") + "_" + s.State.Seed + ".txt";
                string path = System.IO.Path.Combine(dir, name);
                System.IO.File.WriteAllText(path, _record.ToText(s));
                return path;
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[record] " + ex.Message);
                return null;
            }
        }

        /// <summary>The record is for after play: folded by default so a tester glancing at the screen is not told the perspective.</summary>
        void DrawRecord(GameSession s)
        {
            GUILayout.Space(12);
            _recordShown = GUILayout.Toggle(_recordShown, s.Text("ui.record.title"), _button);
            if (!_recordShown) return;
            GUILayout.Label(_record.ToText(s), _small);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button(s.Text("ui.record.copy"), _button)) GUIUtility.systemCopyBuffer = _record.ToText(s);
            GUILayout.EndHorizontal();
            if (_recordPath != null) GUILayout.Label(s.Text("ui.record.saved", _recordPath), _small);
        }

        void DrawScenarioButtons(GameData d)
        {
            if (d.Scenarios.Count == 0) return;
            GUILayout.Space(16);
            GUILayout.Label(d.Strings.Raw("ui.scenarios"), _small);
            foreach (var sc in d.Scenarios)
                if (GUILayout.Button(d.Strings.Raw(sc.Title), _button, GUILayout.Height(48))) _boot.StartScenario(sc.Id);
        }

        void Update()
        {
            if (_stage != null)
            {
                var hold = _minigame as HoldGame;
                if (hold != null) _stage.MinigameHold(hold.Value);
                _stage.Tick(Mathf.Min(Time.deltaTime, 0.1f));
            }
            if (_minigame == null) return;
            _minigame.Tick(Time.deltaTime);
            if (_minigame.Done)
            {
                double score = _minigame.Score;
                _minigame = null;
                if (_collecting == null) BeginPage("미니게임");
                _boot.Do(s => s.SubmitMinigame(score));
                FlushPage();
            }
        }

        // ------------------------------------------------------------ events → pages

        void BeginPage(string title)
        {
            FlushPage();
            _collecting = new Page { Title = title };
        }

        void FlushPage()
        {
            if (_collecting != null && _collecting.HasContent) _pages.Enqueue(_collecting);
            _collecting = null;
        }

        Page Collect
        {
            get
            {
                if (_collecting == null) _collecting = new Page { Title = "" };
                return _collecting;
            }
        }

        void OnGameEvent(GameEvent e)
        {
            if (_stage != null) _stage.OnEvent(e);
            var s = S;
            if (s != null)
            {
                _record.On(s, e);
                if (e.Type == GameEventType.Ending || e.Type == GameEventType.ScenarioEnded) _recordPath = SaveRecord(s);
            }
            switch (e.Type)
            {
                case GameEventType.RunStarted:
                    BeginPage(s.Text("intro.title"));
                    Collect.Lines.Add(e.Text);
                    Collect.Lines.Add("그녀: " + s.Her.Name + " · " + Trait("personality") + " · " + Trait("situation") + " · " + Trait("contact"));
                    FlushPage();
                    break;
                case GameEventType.WeekStarted:
                    Log("── " + e.New + "주차 ──");
                    break;
                case GameEventType.WeekEnding:
                    BeginPage(e.New + "주차 정산");
                    break;
                case GameEventType.WeekEnded:
                    FlushPage();
                    break;
                case GameEventType.CardShown:
                    Log("[" + s.SpeakerName(s.Data.CardMap[e.Id].Speaker) + "] " + e.Text);
                    break;
                case GameEventType.Forecast:
                    Log("  " + s.Text("ui.weather.chance", e.New) + (e.Extra == "umbrella" ? " · " + s.Text("ui.weather.packed") : ""));
                    break;
                case GameEventType.Reply:
                    Collect.Lines.Add("「" + e.Text + "」");
                    Log("  " + e.Text);
                    break;
                case GameEventType.Roll:
                    Collect.Lines.Add(RollLine(e.Roll));
                    Log("  " + RollLine(e.Roll));
                    break;
                case GameEventType.StatChanged:
                {
                    var p = Collect;
                    int cur;
                    if (!p.Deltas.TryGetValue(e.Id, out cur)) p.DeltaOrder.Add(e.Id);
                    p.Deltas[e.Id] = cur + e.Delta;
                    break;
                }
                case GameEventType.MineHit:
                    _discovered.Add("mine");
                    Collect.Lines.Add("[지뢰] " + e.Text);
                    Log("  [지뢰] " + e.Text);
                    break;
                case GameEventType.LoveHit:
                    _discovered.Add("love");
                    Collect.Lines.Add("[통함] " + e.Text);
                    Log("  [통함] " + e.Text);
                    break;
                case GameEventType.MinigameResult:
                    Collect.Lines.Add("점수 " + (e.Score * 100).ToString("0") + "% → " + (e.Extra == "ok" ? "성공" : "실패"));
                    break;
                case GameEventType.MinigameRequested:
                    StartMinigame(s.PendingMinigameSpec);
                    break;
                case GameEventType.ItemChanged:
                    if (e.Delta < 0) Collect.Lines.Add(ItemName(e.Id) + " 사용");
                    break;
                case GameEventType.Ending:
                {
                    BeginPage(e.Text);
                    _collecting.IsEnding = true;
                    EndingDef end;
                    if (s.Data.EndingMap.TryGetValue(e.Id, out end)) _collecting.Lines.Add(s.Text(end.Text));
                    FlushPage();
                    Log("★ " + e.Text);
                    break;
                }
            }
        }

        void Log(string line)
        {
            _log.Add(line);
            if (_log.Count > 300) _log.RemoveAt(0);
        }

        string RollLine(RollResult r)
        {
            var parts = new List<string>();
            foreach (var t in r.Terms) parts.Add(TermName(t.Key) + (t.Value >= 0 ? "+" : "") + t.Value);
            string outcome = S.Text("ui.outcome." + OutcomeKey(r.Outcome));
            return "[판정] d20 " + r.Natural + (r.Modifier >= 0 ? " + " : " - ") + Math.Abs(r.Modifier) + " = " + r.Total
                   + " (목표 " + r.Dc + ") → " + outcome + (parts.Count > 0 ? "\n    " + string.Join(", ", parts.ToArray()) : "");
        }

        static string OutcomeKey(RollOutcome o)
        {
            switch (o)
            {
                case RollOutcome.Crit: return "crit";
                case RollOutcome.Success: return "success";
                case RollOutcome.Fail: return "fail";
                default: return "critfail";
            }
        }

        string TermName(string key)
        {
            var st = S.Data.Strings;
            if (key.StartsWith("stat.")) return st.Raw(key);
            if (key.StartsWith("her.")) return st.Raw(key);
            if (key.StartsWith("item.")) return ItemName(key.Substring(5));
            if (key.StartsWith("memory.")) return "기억:" + key.Substring(7);
            if (key.StartsWith("flag.")) return "아는 것:" + key.Substring(5);
            if (key == "roll.stress") return "스트레스";
            return key;
        }

        string ItemName(string id)
        {
            ItemDef it;
            return S.Data.Items.TryGetValue(id, out it) ? S.Text(it.Name) : id;
        }

        string Trait(string category)
        {
            string id = S.Her.First(category);
            return id != null ? S.Text("her." + category + "." + id) : "?";
        }

        // ------------------------------------------------------------ minigames

        void StartMinigame(MinigameDef spec)
        {
            if (spec == null) return;
            switch (spec.Kind)
            {
                case "tap": _minigame = new TapGame(spec, this); break;
                case "hold": _minigame = new HoldGame(spec, this); break;
                case "cut": _minigame = new CutGame(spec, this); break;
                default: _minigame = new InstantGame(); break;
            }
        }

        internal void Buzz(string name)
        {
            if (_boot != null && _boot.Haptics != null) _boot.Haptics.Play(name);
        }

        // ------------------------------------------------------------ GUI

        void Styles()
        {
            if (_styled) return;
            _styled = true;
            _skin = UiSkin.Build();
            _title = _skin.Title;
            _body = _skin.Body;
            _small = _skin.Small;
            _button = _skin.Button;
            _choice = _skin.Choice;
            _bubble = _skin.Bubble;
            _tag = _skin.Tag;
            _painter.Font = _skin.TextBold;   // stage text comes from strings (names, captions) → needs the full subset
            _headerH = HeaderHeight();
        }

        /// <summary>
        /// First-frame guess for the title row + four stat bars; Header() replaces it with the height it really used.
        /// A fixed 112 hid the fourth bar (외모) under the stage card in the first editor run (Unity 6.3, macOS).
        /// The guess errs tall so the first frame never hides a bar.
        /// </summary>
        float HeaderHeight()
        {
            var probe = new GUIContent("가");
            float title = Mathf.Max(_title.CalcHeight(probe, 200f) + _title.margin.vertical, 30f + _skin.Money.margin.vertical);
            float bar = Mathf.Max(_small.CalcHeight(probe, 64f) + _small.margin.vertical, 14f);
            return Mathf.Ceil(title + 4 * bar + 4f);
        }

        void OnGUI()
        {
            Styles();
            // Portrait phones: width-bound (fills the screen). Landscape/desktop: height-bound, column centered.
            float scale = Mathf.Min(Screen.width / VirtualWidth, Screen.height / MinVirtualHeight);
            GUI.matrix = Matrix4x4.TRS(Vector3.zero, Quaternion.identity, new Vector3(scale, scale, 1));
            float width = Screen.width / scale;
            float height = Screen.height / scale;
            float left = (width - VirtualWidth) / 2f;
            Rect safe = Screen.safeArea;
            float top = (Screen.height - safe.yMax) / scale + 6;
            float bottom = safe.yMin / scale + 6;
            var area = new Rect(left + 10, top, VirtualWidth - 20, height - top - bottom);
            if (Event.current.type == EventType.Repaint)
            {
                // Own the whole screen: cream page, slightly darker margins on wide screens (phone-shaped column).
                UiSkin.Fill(new Rect(0, 0, width, height), left > 1f ? UiSkin.Outside : UiSkin.Page);
                if (left > 1f) UiSkin.Fill(new Rect(left, 0, VirtualWidth, height), UiSkin.Page);
            }

            if (_boot == null) { GUI.Label(area, "GameBootstrap 없음", _body); return; }
            if (!_boot.Ready)
            {
                GUI.Label(area, _boot.LoadError != null ? "데이터 로드 실패\n" + _boot.LoadError : "로딩 중…", _body);
                return;
            }
            var s = S;
            if (s == null)
            {
                GUILayout.BeginArea(area);
                GUILayout.Space(40);
                GUILayout.Label("연애 생존기", new GUIStyle(_skin.Logo) { alignment = TextAnchor.MiddleCenter });
                GUILayout.Label("썸에서 고백까지, 4주를 버텨라", new GUIStyle(_small) { fontSize = 15, alignment = TextAnchor.MiddleCenter });
                GUILayout.Space(40);
                if (GUILayout.Button("새 게임", _skin.Primary, GUILayout.Height(60))) _boot.NewRun();
                if (GUILayout.Button("이어하기", _button, GUILayout.Height(60))) _boot.LoadFromPrefs();
                DrawScenarioButtons(_boot.Data);
                GUILayout.EndArea();
                return;
            }

            float headerH = _headerH;
            // The card (place + her) needs height for her to read; the hero stands outside it, below-left.
            float stageH = Mathf.Clamp(area.height * 0.40f, 200f, 380f);
            var headerRect = new Rect(area.x, area.y, area.width, headerH);
            var stageRect = new Rect(area.x, headerRect.yMax + 2f, area.width, stageH);
            var contentRect = new Rect(area.x, stageRect.yMax + 8f, area.width, area.yMax - stageRect.yMax - 8f);

            GUILayout.BeginArea(headerRect);
            Header(s);
            GUILayout.EndArea();

            // Stage is painted with absolute coordinates outside any layout area (rotations stay correct).
            if (_stage != null && Event.current.type == EventType.Repaint)
            {
                _painter.Begin();
                // The frame is drawn between the card and the hero, so the hero steps over its edge.
                _stage.Paint(_painter, stageRect.x, stageRect.y, stageRect.width, stageRect.height,
                             r => _skin.Frame.Draw(new Rect(r.X, r.Y, r.W, r.H), false, false, false, false));
                _painter.End();
            }

            GUILayout.BeginArea(contentRect);
            _scroll = GUILayout.BeginScrollView(_scroll);
            if (_minigame != null) _minigame.Draw(this, _body, _button);
            else if (_pages.Count > 0) DrawPage(_pages.Peek());
            else if (s.IsEnded) DrawEnding(s);
            else if (_tab != Tab.Main) DrawTab(s);
            else if (s.State.Phase == Phase.Actions) DrawActions(s);
            else if (s.State.Phase == Phase.Cards) DrawCard(s);
            GUILayout.EndScrollView();
            if (_minigame == null && _pages.Count == 0 && !s.IsEnded) Footer(s);
            GUILayout.EndArea();
        }

        void Header(GameSession s)
        {
            var st = s.State;
            GUILayout.BeginHorizontal();
            GUILayout.Label(s.Text("ui.week", st.Week) + " · " + s.Text("stage." + st.Stage) + " · " + s.Her.Name, _title);
            GUILayout.FlexibleSpace();
            GUILayout.Label(st.Stat("money").ToString("N0") + "원", _skin.Money, GUILayout.Width(120), GUILayout.Height(30));
            GUILayout.EndHorizontal();
            Bar(s, "affection", UiSkin.Affection);
            Bar(s, "stress", UiSkin.Stress);
            Bar(s, "stamina", UiSkin.Stamina);
            Bar(s, "looks", UiSkin.Looks);
            // The style estimate (HeaderHeight) runs ~40 px tall because layout margins collapse; after the first paint
            // the header takes the height it actually used, so the stage card sits right under the last bar.
            if (Event.current.type == EventType.Repaint)
            {
                float used = Mathf.Ceil(GUILayoutUtility.GetLastRect().yMax + 4f);
                if (Mathf.Abs(used - _headerH) >= 1f) _headerH = used;
            }
        }

        void Bar(GameSession s, string stat, Color c)
        {
            int v = s.State.Stat(stat);
            GUILayout.BeginHorizontal();
            GUILayout.Label(s.Text("stat." + stat), _small, GUILayout.Width(64));
            Rect r = GUILayoutUtility.GetRect(200, 14, GUILayout.ExpandWidth(true));
            r.y += 3;
            r.height = 10;
            if (Event.current.type == EventType.Repaint) UiSkin.Bar(r, v / 100f, c);
            GUILayout.Label(v.ToString(), _small, GUILayout.Width(32));
            GUILayout.EndHorizontal();
        }

        void Footer(GameSession s)
        {
            GUILayout.Space(4);
            GUILayout.BeginHorizontal();
            TabButton(Tab.Main, "게임");
            if (s.State.Phase == Phase.Actions)
            {
                TabButton(Tab.Routines, s.Text("ui.routines"));
                TabButton(Tab.Shop, s.Text("ui.shop"));
            }
            TabButton(Tab.Her, "그녀");
            TabButton(Tab.Log, "로그");
            GUILayout.EndHorizontal();
        }

        void TabButton(Tab t, string label)
        {
            if (GUILayout.Button(label, _tab == t ? _skin.TabOn : _skin.Tab, GUILayout.Height(40))) { _tab = t; _scroll = Vector2.zero; }
        }

        void DrawPage(Page p)
        {
            if (!string.IsNullOrEmpty(p.Title)) GUILayout.Label(p.Title, _title);
            foreach (var line in p.Lines) GUILayout.Label(line, _body);
            if (p.Deltas.Count > 0)
            {
                GUILayout.Space(6);
                var parts = new List<string>();
                foreach (var k in p.DeltaOrder)
                {
                    int d = p.Deltas[k];
                    if (d == 0) continue;
                    string val = k == "money" ? (d > 0 ? "+" : "") + d.ToString("N0") + "원" : (d > 0 ? "+" : "") + d;
                    string color = (k == "stress" ? d < 0 : d > 0) ? "#2e9d4f" : "#d0453d";
                    parts.Add("<color=" + color + ">" + S.Text("stat." + k) + " " + val + "</color>");
                }
                if (parts.Count > 0) GUILayout.Label(string.Join("   ", parts.ToArray()), _body);
            }
            GUILayout.Space(12);
            if (GUILayout.Button("다음", _skin.Primary, GUILayout.Height(56)))
            {
                _pages.Dequeue();
                _scroll = Vector2.zero;
            }
        }

        void DrawEnding(GameSession s)
        {
            if (s.IsScenario)
            {
                string id = s.State.Scenario;
                ScenarioDef sc;
                s.Data.ScenarioMap.TryGetValue(id, out sc);
                GUILayout.Label(s.Text("ui.scenario.ended"), _title);
                if (sc != null) GUILayout.Label(s.Text(sc.Title), _body);
                DrawRecord(s);
                GUILayout.Space(16);
                if (GUILayout.Button(s.Text("ui.scenario.again"), _skin.Primary, GUILayout.Height(56))) _boot.StartScenario(id);
                if (GUILayout.Button(s.Text("ui.scenario.back"), _button, GUILayout.Height(48))) _boot.ExitToTitle();
                return;
            }
            EndingDef end;
            s.Data.EndingMap.TryGetValue(s.State.EndingId ?? "", out end);
            GUILayout.Label(end != null ? s.Text(end.Title) : s.State.EndingId, _title);
            if (end != null) GUILayout.Label(s.Text(end.Text), _body);
            GUILayout.Space(10);
            GUILayout.Label("그녀는 " + Trait("personality") + " · " + Trait("situation") + " · " + Trait("contact")
                            + "\n사랑의 언어: " + Trait("love") + " · 지뢰: " + Trait("mine"), _small);
            GUILayout.Space(16);
            if (GUILayout.Button(s.Text("ui.restart"), _skin.Primary, GUILayout.Height(56))) _boot.NewRun();
            if (GUILayout.Button("같은 그녀로 다시 (seed " + _lastSeed + ")", _button, GUILayout.Height(48))) _boot.NewRun(_lastSeed);
            DrawRecord(s);
            // Phone test order: one natural run first, then the designated scenes (현황 탭 판단 3).
            DrawScenarioButtons(s.Data);
        }

        // ------------------------------------------------------------ actions

        void DrawActions(GameSession s)
        {
            DrawWeather(s);
            GUILayout.Label(s.Text("ui.actionsLeft", s.State.ActionsLeft), _small);
            // With no actions left every row below is greyed out, so the way forward goes on top
            // (first editor run: the button sat under eight disabled rows and needed a scroll to find).
            bool spent = s.State.ActionsLeft <= 0;
            if (spent)
            {
                if (StartCardsButton(s)) return;   // the week moved on: draw nothing more in this pass
                GUILayout.Space(10);
            }
            foreach (var a in s.Data.ActionList)
            {
                bool needsOption = s.NeedsOption(a);
                var check = needsOption ? null : s.CheckAction(a.Id, null);
                bool anyOk = needsOption ? AnyOptionOk(s, a) : check.Ok;
                string reason = needsOption ? (anyOk ? null : FirstReason(s, a)) : check.Reason;
                string label = s.Text(a.Name) + "  <size=12>" + s.Text(a.Desc) + "</size>";
                if (!anyOk && reason != null)
                {
                    string why = a.Id == "date" && !s.State.Flags.Contains("first_date_done") ? s.Text("action.date.locked") : s.Text(reason);
                    label += "  <size=12>(" + why + ")</size>";
                }
                GUI.enabled = anyOk;
                if (GUILayout.Button(label, _choice))
                {
                    if (needsOption) _expanded = _expanded == a.Id ? null : a.Id;
                    else Act(s, a.Id, null);
                }
                GUI.enabled = true;
                if (needsOption && _expanded == a.Id)
                {
                    foreach (var oid in s.OptionIds(a))
                    {
                        var oc = s.CheckAction(a.Id, oid);
                        string name = a.OptionsFrom == "places" ? s.PlaceName(oid) + PlaceHint(s, oid) : s.Text(s.FindOption(a, oid).Name);
                        string cost = oc.Cost > 0 ? "  " + oc.Cost.ToString("N0") + "원" : "";
                        GUI.enabled = oc.Ok;
                        GUILayout.BeginHorizontal();
                        GUILayout.Space(24);
                        if (GUILayout.Button(name + cost + (oc.Ok ? "" : "  (" + s.Text(oc.Reason) + ")"), _button)) Act(s, a.Id, oid);
                        GUILayout.EndHorizontal();
                        GUI.enabled = true;
                    }
                }
            }
            if (spent) return;
            GUILayout.Space(10);
            StartCardsButton(s);
        }

        bool StartCardsButton(GameSession s)
        {
            string go = s.Text("ui.startCards") + (s.State.ActionsLeft > 0 ? "  (행동 " + s.State.ActionsLeft + "개 남음)" : "");
            if (!GUILayout.Button(go, _skin.Primary, GUILayout.Height(56))) return false;
            BeginPage("");
            _boot.Do(x => x.EndActions());
            FlushPage();
            _scroll = Vector2.zero;
            return true;
        }

        /// <summary>
        /// Weekly forecast (기획서 0-2 rule 3). Looking is free but has to be a tap: only a player who looked can say
        /// "봤어요, 10%였어요" when the shower comes. The umbrella costs a little stamina and is packed for the week.
        /// </summary>
        void DrawWeather(GameSession s)
        {
            var st = s.State;
            GUILayout.BeginHorizontal();
            if (!st.ForecastChecked)
            {
                if (GUILayout.Button(s.Text("ui.weather.check"), _button)) _boot.Do(x => x.CheckForecast(false));
            }
            else
            {
                GUILayout.Label(s.Text("ui.weather.chance", st.RainChance), _small);
                if (st.Umbrella) GUILayout.Label(s.Text("ui.weather.packed"), _small);
                else if (GUILayout.Button(s.Text("ui.weather.umbrella", s.Data.Config.Weather.UmbrellaStamina), _button))
                    _boot.Do(x => x.CheckForecast(true));
            }
            GUILayout.EndHorizontal();
        }

        static bool AnyOptionOk(GameSession s, ActionDef a)
        {
            foreach (var o in s.OptionIds(a)) if (s.CheckAction(a.Id, o).Ok) return true;
            return false;
        }

        static string FirstReason(GameSession s, ActionDef a)
        {
            foreach (var o in s.OptionIds(a)) return s.CheckAction(a.Id, o).Reason;
            return null;
        }

        string PlaceHint(GameSession s, string placeId)
        {
            if (!s.State.Flags.Contains("knows_place." + placeId) && !s.State.Flags.Contains("knows_date_taste")) return "";
            string r = s.DateReaction(placeId);
            if (r == "liked") return " ♥";
            if (r == "disliked") return " ✕";
            return "";
        }

        void Act(GameSession s, string actionId, string optionId)
        {
            var a = s.Data.Actions[actionId];
            BeginPage(s.Text(a.Name) + (optionId != null ? " · " + (a.OptionsFrom == "places" ? s.PlaceName(optionId) : s.Text(s.FindOption(a, optionId).Name)) : ""));
            _boot.Do(x => x.DoAction(actionId, optionId));
            _expanded = null;
            if (_minigame == null) FlushPage();
        }

        // ------------------------------------------------------------ card

        void DrawCard(GameSession s)
        {
            var card = s.CurrentCard;
            if (card == null) return;
            bool herLine = card.Speaker == "her";
            GUILayout.Label(s.SpeakerName(card.Speaker), _skin.Chip);
            GUILayout.Box(s.CurrentCardText(), herLine ? _skin.Bubble : _skin.BubbleSide, GUILayout.ExpandWidth(true));
            if (_showHidden && s.State.Current.ObservedPart != null)
                GUILayout.Label("(디버그) 바뀐 곳: " + s.Data.Strings.Raw("observe." + s.State.Current.ObservedPart), _small);
            GUILayout.Space(8);
            foreach (var cv in s.CurrentChoices())
            {
                string tag = "";
                if (cv.Type == "roll") tag = _showOdds ? "  <size=12>[판정 " + (cv.Odds.Success * 100).ToString("0") + "%]</size>" : "  <size=12>[판정]</size>";
                else if (cv.Type == "minigame") tag = "  <size=12>[미니게임]</size>";
                if (GUILayout.Button(cv.Label + tag, _choice))
                {
                    int idx = cv.Index;
                    BeginPage("");
                    _boot.Do(x => x.Choose(idx));
                    if (_minigame == null) FlushPage();
                }
            }
        }

        // ------------------------------------------------------------ tabs

        void DrawTab(GameSession s)
        {
            switch (_tab)
            {
                case Tab.Routines: DrawRoutines(s); break;
                case Tab.Shop: DrawShop(s); break;
                case Tab.Her: DrawHer(s); break;
                case Tab.Log: DrawLog(s); break;
            }
        }

        void DrawRoutines(GameSession s)
        {
            foreach (var r in s.Data.RoutineList)
            {
                GUILayout.Label(s.Text(r.Name), _body);
                GUILayout.BeginHorizontal();
                string cur;
                s.State.Routines.TryGetValue(r.Id, out cur);
                foreach (var o in r.Options)
                {
                    string rid = r.Id, oid = o.Id;
                    if (GUILayout.Button(s.Text(o.Name), o.Id == cur ? _skin.TabOn : _button)) _boot.Do(x => x.SetRoutine(rid, oid));
                }
                GUILayout.EndHorizontal();
                var opt = s.CurrentRoutineOption(r.Id);
                if (opt != null) GUILayout.Label(EffectsSummary(s, opt.Weekly, opt.CostMult), _small);
                GUILayout.Space(6);
            }
        }

        string EffectsSummary(GameSession s, Newtonsoft.Json.Linq.JObject fx, double costMult)
        {
            var parts = new List<string>();
            if (fx != null)
                foreach (var p in fx.Properties())
                    if (s.Data.IsStat(p.Name)) parts.Add(s.Text("stat." + p.Name) + " " + ((double)p.Value > 0 ? "+" : "") + p.Value + "/주");
            if (Math.Abs(costMult - 1.0) > 0.001) parts.Add("데이트비 ×" + costMult.ToString("0.0"));
            return parts.Count > 0 ? string.Join(" · ", parts.ToArray()) : "변화 없음";
        }

        void DrawShop(GameSession s)
        {
            foreach (var it in s.Data.ItemList)
            {
                var c = s.CheckBuy(it.Id);
                GUILayout.BeginHorizontal();
                GUILayout.Label(s.Text(it.Name) + " ×" + s.State.ItemCount(it.Id) + "\n<size=12>" + s.Text(it.Desc) + "</size>", _body);
                GUI.enabled = c.Ok;
                string id = it.Id;
                if (GUILayout.Button(it.Price.ToString("N0") + "원" + (c.Ok ? "" : "\n" + s.Text(c.Reason)), _button, GUILayout.Width(120)))
                {
                    BeginPage(s.Text(it.Name) + " 구매");
                    _boot.Do(x => x.Buy(id));
                    FlushPage();
                }
                GUI.enabled = true;
                GUILayout.EndHorizontal();
            }
        }

        void DrawHer(GameSession s)
        {
            var her = s.Her;
            GUILayout.Label(her.Name, _title);
            foreach (var cat in new[] { "personality", "situation", "contact", "love", "mine" })
            {
                bool hidden = s.Data.HerGen.Hidden.Contains(cat) && !_discovered.Contains(cat) && !_showHidden;
                string id = her.First(cat);
                string name = hidden ? "???" : s.Text("her." + cat + "." + id);
                string desc = hidden ? "플레이하며 알아내야 한다" : s.Text("her." + cat + "." + id + ".desc");
                GUILayout.Label("<b>" + CatName(cat) + "</b>  " + name + "\n<size=12>" + desc + "</size>", _body);
            }
            var look = new List<string>();
            foreach (var kv in her.Look) look.Add(kv.Key + ":" + kv.Value);
            GUILayout.Label("외형  " + string.Join(", ", look.ToArray()), _small);
            if (s.State.Flags.Contains("knows_date_taste") || _showHidden)
            {
                var liked = new List<string>();
                foreach (var p in her.LikedPlaces) liked.Add(s.PlaceName(p));
                GUILayout.Label("좋아하는 곳: " + string.Join(", ", liked.ToArray()), _small);
            }
            if (s.State.Flags.Contains("knows_food") || _showHidden)
                GUILayout.Label("좋아하는 음식: " + s.ResolveToken("herFood"), _small);
            if (s.State.MemoryRecent.Count > 0) GUILayout.Label("그녀가 기억하는 것: " + string.Join(", ", s.State.MemoryRecent.ToArray()), _small);
        }

        static string CatName(string cat)
        {
            switch (cat)
            {
                case "personality": return "성격";
                case "situation": return "상황";
                case "contact": return "연락";
                case "love": return "사랑의 언어";
                case "mine": return "지뢰";
            }
            return cat;
        }

        void DrawLog(GameSession s)
        {
            GUILayout.BeginHorizontal();
            if (DevControls)
            {
                _showOdds = GUILayout.Toggle(_showOdds, "판정 확률", _button);
                _showHidden = GUILayout.Toggle(_showHidden, "숨김 정보", _button);
            }
            if (_boot.Haptics != null)
            {
                bool on = _boot.Haptics.Enabled;
                bool next = GUILayout.Toggle(on, "진동", _button);
                if (next != on) _boot.Haptics.Enabled = next;
            }
            if (_boot.Analytics != null)
            {
                bool on = _boot.Analytics.Enabled;
                bool next = GUILayout.Toggle(on, "통계 전송", _button);
                if (next != on) _boot.Analytics.Enabled = next;
            }
            GUILayout.EndHorizontal();
            string content = _boot.Content != null ? " · 콘텐츠 " + _boot.Content.Source + " v" + _boot.Content.Version : "";
            if (DevControls)
            {
                GUILayout.BeginHorizontal();
                if (GUILayout.Button("저장", _button)) _boot.SaveToPrefs();
                if (GUILayout.Button("불러오기", _button)) _boot.LoadFromPrefs();
                if (GUILayout.Button("새 게임", _button)) _boot.NewRun();
                GUILayout.EndHorizontal();
                GUILayout.Label("seed " + s.State.Seed + " · tension " + s.State.Tension + " · 센스 " + s.State.Stat("sense") + " · 스펙 " + s.State.Stat("career")
                                + content, _small);
            }
            else
            {
                // Seed and content version only: enough to reproduce a bug report, nothing about her hidden side.
                GUILayout.Label("seed " + s.State.Seed + content, _small);
            }
            for (int i = _log.Count - 1; i >= 0 && i >= _log.Count - 80; i--) GUILayout.Label(_log[i], _small);
        }
    }

    // ================================================================ minigames (IMGUI stand-ins for the final animated versions)

    abstract class MinigameRunner
    {
        public bool Done;
        public double Score;
        public abstract void Tick(float dt);
        public abstract void Draw(DebugPlayUI ui, GUIStyle body, GUIStyle button);

        protected static double Param(MinigameDef spec, string key, double fallback)
        {
            if (spec.Params == null || spec.Params[key] == null) return fallback;
            return (double)spec.Params[key];
        }

        protected static void Meter(float value, float zoneFrom, float zoneTo, Color fill)
        {
            Rect r = GUILayoutUtility.GetRect(300, 34, GUILayout.ExpandWidth(true));
            var old = GUI.color;
            GUI.color = new Color(0, 0, 0, 0.3f);
            GUI.DrawTexture(r, Texture2D.whiteTexture);
            if (zoneTo > zoneFrom)
            {
                GUI.color = new Color(0.3f, 0.85f, 0.4f, 0.55f);
                GUI.DrawTexture(new Rect(r.x + r.width * zoneFrom, r.y, r.width * (zoneTo - zoneFrom), r.height), Texture2D.whiteTexture);
            }
            GUI.color = fill;
            GUI.DrawTexture(new Rect(r.x + r.width * Mathf.Clamp01(value) - 3, r.y - 4, 6, r.height + 8), Texture2D.whiteTexture);
            GUI.color = old;
        }
    }

    /// <summary>Exercise: tap as fast as possible for N seconds. Score = taps / target.</summary>
    sealed class TapGame : MinigameRunner
    {
        readonly DebugPlayUI _ui;
        readonly float _seconds;
        readonly int _target;
        float _left;
        int _taps;
        bool _started;

        public TapGame(MinigameDef spec, DebugPlayUI ui)
        {
            _ui = ui;
            _seconds = (float)Param(spec, "seconds", 5);
            _target = (int)Param(spec, "targetTaps", 30);
            _left = _seconds;
        }

        public override void Tick(float dt)
        {
            if (!_started || Done) return;
            _left -= dt;
            if (_left <= 0)
            {
                Done = true;
                Score = Math.Min(1.0, (double)_taps / _target);
            }
        }

        public override void Draw(DebugPlayUI ui, GUIStyle body, GUIStyle button)
        {
            GUILayout.Label("운동! 연타하세요  " + (_started ? _left.ToString("0.0") + "초" : "(첫 터치에 시작)"), body);
            Meter((float)_taps / _target, 0, 0, Color.white);
            GUILayout.Label(_taps + " / " + _target, body);
            if (GUILayout.Button("연타!", button, GUILayout.Height(200)))
            {
                _started = true;
                _taps++;
                _ui.Buzz(_taps % 5 == 0 ? "medium" : "tap");
                if (_ui.Stage != null) _ui.Stage.MinigameTap();
            }
        }
    }

    /// <summary>
    /// Hold to fill the gauge and release inside the green zone (night call "you hang up first", carrying bags).
    /// Overfilling = fail.
    /// </summary>
    sealed class HoldGame : MinigameRunner
    {
        readonly DebugPlayUI _ui;
        readonly float _from, _to, _seconds;
        float _value;
        bool _holding, _wasHolding, _heldThisFrame;

        public float Value { get { return _value; } }
        float _tickTimer;

        public HoldGame(MinigameDef spec, DebugPlayUI ui)
        {
            _ui = ui;
            var zone = spec.Params != null ? spec.Params["zone"] as Newtonsoft.Json.Linq.JArray : null;
            _from = zone != null ? (float)zone[0] : 0.6f;
            _to = zone != null ? (float)zone[1] : 0.85f;
            _seconds = (float)Param(spec, "seconds", 3);
        }

        public override void Tick(float dt)
        {
            if (Done) return;
            _holding = _heldThisFrame;
            _heldThisFrame = false;
            if (_holding)
            {
                _value += dt / _seconds;
                _tickTimer -= dt;
                if (_tickTimer <= 0) { _ui.Buzz("tap"); _tickTimer = 0.25f; }
                if (_value >= 1f) Finish();
            }
            else if (_wasHolding)
            {
                Finish();
            }
            _wasHolding = _holding;
        }

        void Finish()
        {
            Done = true;
            float c = (_from + _to) / 2f, half = (_to - _from) / 2f;
            if (_value >= _from && _value <= _to) Score = 0.5 + 0.5 * (1 - Mathf.Abs(_value - c) / half);
            else if (_value < _from) Score = 0.45 * (_value / _from);
            else Score = 0.1;
        }

        public override void Draw(DebugPlayUI ui, GUIStyle body, GUIStyle button)
        {
            GUILayout.Label("누르고 있다가 초록 구간에서 손을 떼세요", body);
            Meter(_value, _from, _to, Color.white);
            if (GUILayout.RepeatButton(_holding ? "버티는 중…" : "꾹 누르기", button, GUILayout.Height(200))) _heldThisFrame = true;
        }
    }

    /// <summary>Haircut: a needle swings; press at the center. Score = average accuracy of N cuts.</summary>
    sealed class CutGame : MinigameRunner
    {
        readonly DebugPlayUI _ui;
        readonly int _cuts;
        readonly float _speed;
        float _t;
        readonly List<float> _hits = new List<float>();

        public CutGame(MinigameDef spec, DebugPlayUI ui)
        {
            _ui = ui;
            _cuts = (int)Param(spec, "cuts", 3);
            _speed = (float)Param(spec, "speed", 1);
        }

        float Pos { get { return Mathf.PingPong(_t * _speed * 1.4f, 1f); } }

        public override void Tick(float dt)
        {
            if (!Done) _t += dt;
        }

        public override void Draw(DebugPlayUI ui, GUIStyle body, GUIStyle button)
        {
            GUILayout.Label("가운데에서 자르세요  (" + _hits.Count + "/" + _cuts + ")", body);
            Meter(Pos, 0.42f, 0.58f, Color.white);
            if (_hits.Count > 0)
            {
                var parts = new List<string>();
                foreach (var h in _hits) parts.Add((h * 100).ToString("0") + "%");
                GUILayout.Label(string.Join("  ", parts.ToArray()), body);
            }
            if (GUILayout.Button("싹둑!", button, GUILayout.Height(200)) && !Done)
            {
                float acc = 1f - Mathf.Abs(Pos - 0.5f) * 2f;
                _hits.Add(acc);
                _ui.Buzz(acc > 0.8f ? "medium" : "light");
                if (_ui.Stage != null) _ui.Stage.MinigameSnip(acc);
                if (_hits.Count >= _cuts)
                {
                    float sum = 0;
                    foreach (var h in _hits) sum += h;
                    Score = sum / _hits.Count;
                    Done = true;
                }
            }
        }
    }

    sealed class InstantGame : MinigameRunner
    {
        public override void Tick(float dt) { Done = true; Score = 0.6; }
        public override void Draw(DebugPlayUI ui, GUIStyle body, GUIStyle button) { }
    }
}
