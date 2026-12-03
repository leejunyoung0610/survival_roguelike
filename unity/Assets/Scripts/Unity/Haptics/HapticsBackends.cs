using System;
using LoveSurvival.Core;
using UnityEngine;
#if UNITY_IOS && !UNITY_EDITOR
using System.Runtime.InteropServices;
#endif

namespace LoveSurvival.UnityView
{
    public static class HapticsBackends
    {
        public static IHapticsBackend ForPlatform()
        {
#if UNITY_IOS && !UNITY_EDITOR
            return new IosHaptics();
#elif UNITY_ANDROID && !UNITY_EDITOR
            return new AndroidHaptics();
#else
            return new EditorHaptics();
#endif
        }
    }

    /// <summary>Editor / desktop: logs instead of vibrating (Steam builds can map this to controller rumble later).</summary>
    public sealed class EditorHaptics : IHapticsBackend
    {
        public static bool Log = false;
        public bool Supported { get { return false; } }
        public void Play(HapticPatternDef pattern)
        {
            if (Log) Debug.Log("[haptic] " + (pattern.Ios ?? "?"));
        }
    }

#if UNITY_IOS && !UNITY_EDITOR
    /// <summary>iOS: UIImpact/UINotification/UISelection feedback generators (Plugins/iOS/LSHaptics.mm).</summary>
    public sealed class IosHaptics : IHapticsBackend
    {
        [DllImport("__Internal")] static extern void LS_HapticImpact(int style);
        [DllImport("__Internal")] static extern void LS_HapticNotification(int type);
        [DllImport("__Internal")] static extern void LS_HapticSelection();

        public bool Supported { get { return true; } }

        public void Play(HapticPatternDef p)
        {
            switch (p.Ios)
            {
                case "selection": LS_HapticSelection(); break;
                case "impact_light": LS_HapticImpact(0); break;
                case "impact_medium": LS_HapticImpact(1); break;
                case "impact_heavy": LS_HapticImpact(2); break;
                case "impact_soft": LS_HapticImpact(3); break;
                case "impact_rigid": LS_HapticImpact(4); break;
                case "notify_success": LS_HapticNotification(0); break;
                case "notify_warning": LS_HapticNotification(1); break;
                case "notify_error": LS_HapticNotification(2); break;
                default: LS_HapticImpact(1); break;
            }
        }
    }
#endif

#if UNITY_ANDROID && !UNITY_EDITOR
    /// <summary>
    /// Android: Vibrator + VibrationEffect.createWaveform (API 26+) with amplitudes when the motor supports it,
    /// legacy vibrate(long[], -1) below API 26.
    /// </summary>
    public sealed class AndroidHaptics : IHapticsBackend
    {
        AndroidJavaObject _vibrator;
        int _sdk;
        bool _amplitude;

        public AndroidHaptics()
        {
            try
            {
                using (var version = new AndroidJavaClass("android.os.Build$VERSION")) _sdk = version.GetStatic<int>("SDK_INT");
                using (var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                using (var activity = player.GetStatic<AndroidJavaObject>("currentActivity"))
                {
                    _vibrator = activity.Call<AndroidJavaObject>("getSystemService", "vibrator");
                }
                if (_vibrator != null && !_vibrator.Call<bool>("hasVibrator")) _vibrator = null;
                if (_vibrator != null && _sdk >= 26) _amplitude = _vibrator.Call<bool>("hasAmplitudeControl");
            }
            catch (Exception e)
            {
                Debug.LogWarning("Haptics unavailable: " + e.Message);
                _vibrator = null;
            }
        }

        public bool Supported { get { return _vibrator != null; } }

        public void Play(HapticPatternDef p)
        {
            if (_vibrator == null)
            {
                // Also makes Unity add the VIBRATE permission to the manifest.
                Handheld.Vibrate();
                return;
            }
            long[] timings = p.Android != null && p.Android.Length > 0 ? p.Android : new long[] { 0, 30 };
            try
            {
                if (_sdk >= 26)
                {
                    using (var ve = new AndroidJavaClass("android.os.VibrationEffect"))
                    {
                        AndroidJavaObject effect;
                        if (_amplitude && p.Amp != null && p.Amp.Length == timings.Length)
                            effect = ve.CallStatic<AndroidJavaObject>("createWaveform", timings, p.Amp, -1);
                        else
                            effect = ve.CallStatic<AndroidJavaObject>("createWaveform", timings, -1);
                        using (effect) _vibrator.Call("vibrate", effect);
                    }
                }
                else
                {
                    _vibrator.Call("vibrate", timings, -1);
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning("vibrate failed: " + e.Message);
            }
        }
    }
#endif
}
