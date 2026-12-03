// Only for the type-check build. The UnityEngine.Modules NuGet DLLs come from standalone players and lack
// mobile-only APIs that the real editor provides for iOS/Android targets. Never copy this into Assets/.
#if UNITY_ANDROID || UNITY_IOS
namespace UnityEngine
{
    public static class Handheld
    {
        public static void Vibrate() { }
    }
}
#endif
