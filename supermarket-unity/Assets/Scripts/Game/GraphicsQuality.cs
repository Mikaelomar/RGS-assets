// Graphics quality (port of the web Engine's quality profiles): LOW, MEDIUM and HIGH set the shadows, the
// anti-aliasing, the rendering resolution on phones and the number of shoppers. AUTO picks one for the device and
// then watches the frame rate: when the game runs slowly it lowers the resolution first, then the quality (with a
// toast), and raises the resolution again when there is room.
using System;
using UnityEngine;

namespace Supermarket
{
    public static class GraphicsQuality
    {
        /// <summary>The player's setting: "auto", "low", "medium" or "high".</summary>
        public static string Setting { get; private set; } = "auto";
        /// <summary>The quality in use: "low", "medium" or "high".</summary>
        public static string Level { get; private set; } = "high";
        /// <summary>Rendered pixels per screen pixel: 1 = the screen's own resolution (phones render below it).</summary>
        public static float ResScale { get; private set; } = 1;
        /// <summary>The auto mode lowered the quality (shown with a toast).</summary>
        public static event Action<string> Dropped;

        static int nativeW, nativeH;
        static bool pending;
        // the auto mode's extra resolution factor (0.55..1) on top of the level's
        static float autoScale = 1;
        static string autoDropped;
        static float perfT, perfWorst, warmup = 6;
        static int perfFrames, slowStreak, fastStreak;

        public static bool Adaptive => Setting == "auto";

        /// <summary>The most shoppers at a time (skinned characters are the heaviest thing to draw).</summary>
        public static int MaxCustomers => Application.isMobilePlatform
            ? (Level == "low" ? 11 : 16)
            : (Level == "low" ? 16 : Level == "medium" ? 24 : 30);

        /// <summary>A sensible starting quality for the device (web detectQuality).</summary>
        public static string Detect()
        {
            if (!Application.isMobilePlatform) return "high";
            int mem = SystemInfo.systemMemorySize; // MB
            int cores = SystemInfo.processorCount;
            if (Application.platform == RuntimePlatform.IPhonePlayer) return mem >= 3500 ? "high" : mem >= 2500 ? "medium" : "low";
            if (mem >= 5000 && cores >= 8) return "high";
            if (mem >= 2700 && cores >= 6) return "medium";
            return "low";
        }

        /// <summary>Applies the player's setting (at start and when it changes in the settings).</summary>
        public static void Set(string setting)
        {
            if (setting != "low" && setting != "medium" && setting != "high") setting = "auto";
            if (nativeW == 0)
            {
                // the screen's own resolution, landscape (the game turns only between the two landscape ways)
                nativeW = Mathf.Max(Screen.width, Screen.height);
                nativeH = Mathf.Min(Screen.width, Screen.height);
            }
            Setting = setting;
            if (setting == "auto")
            {
                Apply(autoDropped ?? Detect());
            }
            else
            {
                autoDropped = null;
                autoScale = 1;
                Apply(setting);
            }
            ResetMeasure();
        }

        static void Apply(string level)
        {
            Level = level;
            bool mobile = Application.isMobilePlatform;
            switch (level)
            {
                case "low":
                    QualitySettings.shadows = ShadowQuality.Disable;
                    QualitySettings.shadowDistance = 0;
                    QualitySettings.antiAliasing = 0;
                    QualitySettings.pixelLightCount = 1;
                    QualitySettings.anisotropicFiltering = AnisotropicFiltering.Disable;
                    QualitySettings.skinWeights = SkinWeights.TwoBones;
                    break;
                case "medium":
                    QualitySettings.shadows = ShadowQuality.HardOnly;
                    QualitySettings.shadowResolution = ShadowResolution.Medium;
                    QualitySettings.shadowDistance = 28;
                    QualitySettings.shadowCascades = 1;
                    QualitySettings.antiAliasing = 0;
                    QualitySettings.pixelLightCount = 2;
                    QualitySettings.anisotropicFiltering = AnisotropicFiltering.Enable;
                    QualitySettings.skinWeights = SkinWeights.FourBones;
                    break;
                default:
                    QualitySettings.shadows = ShadowQuality.All;
                    QualitySettings.shadowResolution = mobile ? ShadowResolution.High : ShadowResolution.VeryHigh;
                    QualitySettings.shadowDistance = 40;
                    QualitySettings.shadowCascades = 2;
                    QualitySettings.antiAliasing = mobile ? 2 : 4;
                    QualitySettings.pixelLightCount = 2;
                    QualitySettings.anisotropicFiltering = mobile ? AnisotropicFiltering.Enable : AnisotropicFiltering.ForceEnable;
                    QualitySettings.skinWeights = SkinWeights.FourBones;
                    break;
            }
            ApplyResolution();
        }

        /// <summary>Phones render at most about 1080 lines (HIGH), 860 (MEDIUM) or 720 (LOW), times the auto factor.
        /// Computers and the editor keep their window's resolution.</summary>
        static void ApplyResolution()
        {
            if (!Application.isMobilePlatform || nativeH <= 0) { ResScale = 1; return; }
            float lines = Level == "low" ? 720 : Level == "medium" ? 860 : 1080;
            float scale = Mathf.Min(1f, lines / nativeH) * autoScale;
            // never below 540 lines: the labels and the texts get too blurry to read
            scale = Mathf.Clamp(scale, Mathf.Min(1f, 540f / nativeH), 1f);
            int w = Mathf.RoundToInt(nativeW * scale), h = Mathf.RoundToInt(nativeH * scale);
            ResScale = w / (float)nativeW;
            if (Screen.width < Screen.height)
            {
                // still turning to landscape: try again from Tick
                pending = true;
                return;
            }
            pending = false;
            if (Mathf.Abs(Screen.width - w) > 2 || Mathf.Abs(Screen.height - h) > 2)
                Screen.SetResolution(w, h, FullScreenMode.FullScreenWindow);
        }

        /// <summary>Starts the measuring over (after loading, an ad or the app coming back).</summary>
        public static void ResetMeasure()
        {
            warmup = 6;
            perfT = 0;
            perfFrames = 0;
            perfWorst = 0;
            slowStreak = 0;
            fastStreak = 0;
        }

        /// <summary>Every frame with the real frame time (web Engine.tickPerf).</summary>
        public static void Tick(float unscaledDt)
        {
            if (pending) ApplyResolution();
            if (!Adaptive) return;
            if (warmup > 0)
            {
                warmup -= unscaledDt;
                return;
            }
            perfT += unscaledDt;
            perfFrames++;
            perfWorst = Mathf.Max(perfWorst, unscaledDt);
            if (perfT < 2) return;
            float fps = perfFrames / perfT;
            // one-off spike (loading, an ad closing) on an otherwise fast device
            bool hitch = perfWorst > 0.35f && fps > 12;
            perfT = 0;
            perfFrames = 0;
            perfWorst = 0;
            if (hitch) return;
            if (fps < 40)
            {
                fastStreak = 0;
                float min = MinAutoScale();
                if (Application.isMobilePlatform && autoScale > min + 0.02f)
                {
                    autoScale = Mathf.Max(min, autoScale * 0.86f);
                    ApplyResolution();
                }
                else if (++slowStreak >= 3 && Level != "low")
                {
                    slowStreak = 0;
                    string q = Level == "high" ? "medium" : "low";
                    autoDropped = q;
                    autoScale = 1;
                    Apply(q);
                    warmup = 3;
                    Dropped?.Invoke(q);
                }
            }
            else if (fps > 56)
            {
                slowStreak = 0;
                if (autoScale < 1 && ++fastStreak >= 2)
                {
                    fastStreak = 0;
                    autoScale = Mathf.Min(1, autoScale * 1.1f);
                    ApplyResolution();
                }
            }
            else
            {
                slowStreak = 0;
                fastStreak = 0;
            }
        }

        /// <summary>The auto factor stops where the picture would go below 540 lines.</summary>
        static float MinAutoScale()
        {
            if (nativeH <= 0) return 1;
            float lines = Level == "low" ? 720 : Level == "medium" ? 860 : 1080;
            float levelScale = Mathf.Min(1f, lines / nativeH);
            return Mathf.Clamp(540f / nativeH / levelScale, 0.55f, 1f);
        }
    }
}
