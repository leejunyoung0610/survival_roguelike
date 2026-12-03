using System.Collections.Generic;
using LoveSurvival.Core;
using UnityEngine;

namespace LoveSurvival.UnityView
{
    /// <summary>Plays a named haptic pattern from haptics.json on the current platform.</summary>
    public interface IHapticsBackend
    {
        bool Supported { get; }
        void Play(HapticPatternDef pattern);
    }

    /// <summary>
    /// Maps the core's haptic names ("crit", "heart_crack", "coin" …) to patterns and throttles bursts,
    /// so a card that changes five stats does not buzz five times in one frame.
    /// </summary>
    public sealed class HapticsService
    {
        const string PrefKey = "ls.haptics";
        readonly HapticsDef _def;
        readonly IHapticsBackend _backend;
        float _lastPlay = -10f;
        int _lastPriority;

        /// <summary>Minimum seconds between two patterns; a stronger pattern may interrupt a weaker one.</summary>
        public float MinInterval = 0.08f;

        public bool Enabled
        {
            get { return PlayerPrefs.GetInt(PrefKey, 1) == 1; }
            set { PlayerPrefs.SetInt(PrefKey, value ? 1 : 0); }
        }

        public bool Supported { get { return _backend.Supported; } }

        public HapticsService(HapticsDef def, IHapticsBackend backend = null)
        {
            _def = def ?? new HapticsDef();
            _backend = backend ?? HapticsBackends.ForPlatform();
        }

        public void Play(string name)
        {
            if (!Enabled || string.IsNullOrEmpty(name)) return;
            HapticPatternDef p;
            if (_def.Patterns == null || !_def.Patterns.TryGetValue(name, out p)) return;
            int priority = Priority(p);
            float now = Time.unscaledTime;
            if (now - _lastPlay < MinInterval && priority <= _lastPriority) return;
            _lastPlay = now;
            _lastPriority = priority;
            _backend.Play(p);
        }

        static int Priority(HapticPatternDef p)
        {
            // Longer / stronger patterns win ties.
            int sum = 0;
            if (p.Amp != null) foreach (var a in p.Amp) sum += a;
            return sum;
        }

        public IEnumerable<string> PatternNames { get { return _def.Patterns.Keys; } }
    }
}
