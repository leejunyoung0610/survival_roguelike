using System;
using System.Collections;
using LoveSurvival.Core;
using UnityEngine;

namespace LoveSurvival.UnityView
{
    /// <summary>
    /// Owns GameData + GameSession for the scene, pumps core events to views every call, routes haptics.
    /// Views never mutate the session directly: they call Do(s => s.Choose(i)) so events are always delivered.
    /// If no GameBootstrap exists in the first scene, one is created automatically with the debug UI
    /// (so pressing Play in an empty project runs the slice).
    /// </summary>
    [DefaultExecutionOrder(-100)]
    public sealed class GameBootstrap : MonoBehaviour
    {
        public static GameBootstrap Instance { get; private set; }

        /// <summary>Set false (e.g. from an editor script) to stop the auto-created debug setup.</summary>
        public static bool AutoCreate = true;

        [Tooltip("String table language (manifest strings key).")]
        public string language = "ko";
        [Tooltip("0 = random seed per run.")]
        public int fixedSeed = 0;
        public bool startOnLoad = true;

        public GameData Data { get; private set; }
        /// <summary>Where the data came from (bundled / downloaded pack) and its content version.</summary>
        public LoadedContent Content { get; private set; }
        public GameSession Session { get; private set; }
        public HapticsService Haptics { get; private set; }
        public AnalyticsService Analytics { get; private set; }
        public string LoadError { get; private set; }
        public bool Ready { get { return Data != null; } }

        /// <summary>Every core event, in order. Haptic events are already played when this fires.</summary>
        public event Action<GameEvent> OnGameEvent;
        public event Action OnRunStarted;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void AutoBootstrap()
        {
            if (!AutoCreate) return;
#if UNITY_2023_1_OR_NEWER
            if (FindFirstObjectByType<GameBootstrap>() != null) return;
#else
            if (FindObjectOfType<GameBootstrap>() != null) return;
#endif
            var go = new GameObject("LoveSurvival (auto)");
            go.AddComponent<GameBootstrap>();
            go.AddComponent<DebugPlayUI>();
            DontDestroyOnLoad(go);
        }

        void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
            Application.targetFrameRate = 60;
        }

        IEnumerator Start()
        {
            yield return DataLoader.Load(language, c => { Content = c; Data = c.Data; }, e => LoadError = e);
            if (Data == null)
            {
                Debug.LogError("[LoveSurvival] data load failed: " + LoadError);
                yield break;
            }
            Debug.Log("[content] " + Content.Source + " · version " + Content.Version);
            Haptics = new HapticsService(Data.Haptics);
            Analytics = new AnalyticsService(Content.Remote, Content.Version);
            StartCoroutine(FlushAnalyticsLoop());
            if (startOnLoad && !LoadFromPrefs()) NewRun();
            // Newer content downloads in the background and is used from the next launch.
            StartCoroutine(ContentCache.CheckForUpdate(Content.Remote, Content.Manifest, Content.Files, m => Debug.Log("[content] " + m)));
        }

        public void NewRun(int seed = 0)
        {
            if (Data == null) return;
            if (seed == 0) seed = fixedSeed != 0 ? fixedSeed : (Environment.TickCount & 0x7FFFFFFF) | 1;
            ClearSave();   // a finished or abandoned run must not come back on the next launch
            Session = new GameSession(Data);
            if (Analytics != null) Analytics.Attach(Session);
            Session.StartRun(seed);
            if (OnRunStarted != null) OnRunStarted();
            Pump();
        }

        /// <summary>
        /// Designated test scene (현황 탭 판단 3): same situation for every tester, new her and perspective per seed.
        /// It never touches the save slot, so a natural run in progress is not lost.
        /// </summary>
        public void StartScenario(string id, int seed = 0)
        {
            if (Data == null || !Data.ScenarioMap.ContainsKey(id)) return;
            if (seed == 0) seed = (Environment.TickCount & 0x7FFFFFFF) | 1;
            Session = new GameSession(Data);
            if (Analytics != null) Analytics.Attach(Session);
            Session.StartScenario(id, seed);
            if (OnRunStarted != null) OnRunStarted();
            Pump();
        }

        /// <summary>Back to the title screen (the save slot is left as it is).</summary>
        public void ExitToTitle()
        {
            Session = null;
        }

        /// <summary>Run a session command and deliver the resulting events.</summary>
        public void Do(Action<GameSession> command)
        {
            if (Session == null) return;
            try
            {
                command(Session);
            }
            catch (Exception e)
            {
                Debug.LogException(e);
            }
            Pump();
        }

        public void Pump()
        {
            if (Session == null) return;
            foreach (var e in Session.DrainEvents())
            {
                if (e.Type == GameEventType.Haptic && Haptics != null) Haptics.Play(e.Id);
                if (e.Type == GameEventType.Warning) Debug.LogWarning("[core] " + e.Extra);
                if (e.Type == GameEventType.Ending) ClearSave();
                if (Analytics != null) Analytics.OnGameEvent(e);
                if (OnGameEvent != null) OnGameEvent(e);
            }
        }

        // ------------------------------------------------------------ save / resume

        const string SaveKey = "ls.save.slice";
        const string SaveContentKey = "ls.save.slice.content";

        public void SaveToPrefs()
        {
            if (Session == null || Session.IsEnded || Session.IsScenario) return;
            PlayerPrefs.SetString(SaveKey, Session.SaveJson());
            PlayerPrefs.SetInt(SaveContentKey, Content != null ? Content.Version : 0);
            PlayerPrefs.Save();
        }

        public void ClearSave()
        {
            PlayerPrefs.DeleteKey(SaveKey);
            PlayerPrefs.DeleteKey(SaveContentKey);
        }

        public bool LoadFromPrefs()
        {
            if (Data == null || !PlayerPrefs.HasKey(SaveKey)) return false;
            int savedWith = PlayerPrefs.GetInt(SaveContentKey, 0);
            if (Content != null && savedWith != 0 && savedWith != Content.Version)
                Debug.Log("[content] resuming a run saved with content v" + savedWith + " on v" + Content.Version);
            var s = new GameSession(Data);
            try { s.LoadJson(PlayerPrefs.GetString(SaveKey)); }
            catch (Exception e)
            {
                Debug.LogWarning("save discarded: " + e.Message);
                PlayerPrefs.DeleteKey(SaveKey);
                return false;
            }
            Session = s;
            if (Analytics != null) { Analytics.Attach(s); Analytics.Track(new Core.Analytics.AnalyticsEvent("run_resume").With("week", s.State.Week)); }
            if (OnRunStarted != null) OnRunStarted();
            return true;
        }

        void OnApplicationPause(bool paused)
        {
            if (!paused) return;
            SaveToPrefs();
            if (Analytics != null)
            {
                Analytics.Track(new Core.Analytics.AnalyticsEvent("app_pause"));
                StartCoroutine(Analytics.Flush());
            }
        }

        IEnumerator FlushAnalyticsLoop()
        {
            var wait = new WaitForSecondsRealtime(60f);
            while (true)
            {
                yield return wait;
                if (Analytics != null) yield return Analytics.Flush();
            }
        }

        void OnApplicationQuit()
        {
            SaveToPrefs();
        }
    }
}
