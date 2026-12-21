// Short vibrations on phones (port of haptic() in core/Platform.ts): a light tick when a product goes on a shelf,
// a box is picked up or an item is scanned, a stronger one when a card payment is approved, the forks lift a
// pallet, a level is reached or builders start an expansion. Off in the settings ("Vibration").
using UnityEngine;

namespace Supermarket
{
    public static class Haptics
    {
        /// <summary>Settings: vibration on/off.</summary>
        public static bool enabled = true;
        static float lastT = -1;

#if UNITY_ANDROID && !UNITY_EDITOR
        static AndroidJavaObject vibrator;
        static AndroidJavaClass effects;
        static int sdk;
        static bool init, broken;

        static void Android(long ms, int amplitude)
        {
            if (broken) return;
            try
            {
                if (!init)
                {
                    init = true;
                    using (var version = new AndroidJavaClass("android.os.Build$VERSION")) sdk = version.GetStatic<int>("SDK_INT");
                    using (var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                    using (var activity = player.GetStatic<AndroidJavaObject>("currentActivity"))
                        vibrator = activity.Call<AndroidJavaObject>("getSystemService", "vibrator");
                    if (sdk >= 26) effects = new AndroidJavaClass("android.os.VibrationEffect");
                }
                if (vibrator == null) { broken = true; return; }
                if (effects != null)
                {
                    using (var effect = effects.CallStatic<AndroidJavaObject>("createOneShot", ms, amplitude))
                        vibrator.Call("vibrate", effect);
                }
                else vibrator.Call("vibrate", ms);
            }
            catch (System.Exception)
            {
                // no vibrator or no permission: fall back to the system buzz for the strong ones only
                broken = true;
            }
        }
#endif

        /// <summary>"light", "medium" or "heavy".</summary>
        public static void Play(string kind = "light")
        {
            if (!enabled || !Application.isMobilePlatform) return;
            // a burst of scans or shelf pops feels like one long buzz: at most one tick every 60 ms
            float now = Time.unscaledTime;
            if (now - lastT < 0.06f) return;
            lastT = now;
#if UNITY_ANDROID && !UNITY_EDITOR
            long ms = kind == "heavy" ? 45 : kind == "medium" ? 22 : 10;
            int amp = kind == "heavy" ? 255 : kind == "medium" ? 170 : 90;
            Android(ms, amp);
            // (Handheld.Vibrate is referenced so that the build adds the VIBRATE permission)
            if (broken && kind == "heavy") Handheld.Vibrate();
#elif UNITY_IOS && !UNITY_EDITOR
            // iOS has no short vibration without a native plugin: only the strong moments buzz
            if (kind == "heavy") Handheld.Vibrate();
#endif
        }
    }
}
