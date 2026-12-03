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
        public GameSession Session { get; private set; }
        public HapticsService Haptics { get; private set; }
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
            yield return DataLoader.Load(language, d => Data = d, e => LoadError = e);
            if (Data == null)
            {
                Debug.LogError("[LoveSurvival] data load failed: " + LoadError);
                yield break;
            }
            Haptics = new HapticsService(Data.Haptics);
            if (startOnLoad) NewRun();
        }

        public void NewRun(int seed = 0)
        {
            if (Data == null) return;
            if (seed == 0) seed = fixedSeed != 0 ? fixedSeed : (Environment.TickCount & 0x7FFFFFFF) | 1;
            Session = new GameSession(Data);
            Session.StartRun(seed);
            if (OnRunStarted != null) OnRunStarted();
            Pump();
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
                if (OnGameEvent != null) OnGameEvent(e);
            }
        }

        // ------------------------------------------------------------ save / resume

        const string SaveKey = "ls.save.slice";

        public void SaveToPrefs()
        {
            if (Session == null || Session.IsEnded) return;
            PlayerPrefs.SetString(SaveKey, Session.SaveJson());
            PlayerPrefs.Save();
        }

        public bool LoadFromPrefs()
        {
            if (Data == null || !PlayerPrefs.HasKey(SaveKey)) return false;
            var s = new GameSession(Data);
            try { s.LoadJson(PlayerPrefs.GetString(SaveKey)); }
            catch (Exception e)
            {
                Debug.LogWarning("save discarded: " + e.Message);
                PlayerPrefs.DeleteKey(SaveKey);
                return false;
            }
            Session = s;
            if (OnRunStarted != null) OnRunStarted();
            return true;
        }

        void OnApplicationPause(bool paused)
        {
            if (paused) SaveToPrefs();
        }

        void OnApplicationQuit()
        {
            SaveToPrefs();
        }
    }
}
