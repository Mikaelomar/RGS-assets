// Ads at natural breaks (port of the web version's ads.ts). Interstitials only at calm moments (after a register
// shift, after the day summary...), at most `perHour` an hour and never two within `minGap` seconds; rewarded
// ads only when the player asks for one. The AdMob calls live in AdMobBridge (compiled when the Google Mobile
// Ads plugin is in the project); without it (the editor, a desktop build) the ads are skipped.
using System;
using UnityEngine;

namespace Supermarket
{
    public static class Ads
    {
        public static int perHour = 10;
        public static float minGap = 360, firstAfter = 150;
        static float lastShown = -9999;
        static int shownThisHour;
        static float hourStart;

        /// <summary>The ad SDK (null = no ads in this build).</summary>
        public static IAdProvider provider;

        public static bool RewardedReady => provider != null && provider.RewardedReady;

        public static void Init()
        {
            hourStart = Time.realtimeSinceStartup;
#if GOOGLE_MOBILE_ADS && !UNITY_EDITOR
            provider = new AdMobBridge();
#endif
            provider?.Init();
        }

        /// <summary>A natural break: an interstitial is shown if one is due.</summary>
        public static void Break(string reason)
        {
            float now = Time.realtimeSinceStartup;
            if (now - hourStart > 3600) { hourStart = now; shownThisHour = 0; }
            if (now < firstAfter || now - lastShown < minGap || shownThisHour >= perHour) return;
            if (provider == null || !provider.InterstitialReady) return;
            lastShown = now;
            shownThisHour++;
            provider.ShowInterstitial();
        }

        /// <summary>A rewarded ad the player asked for; done(true) when the reward was earned.</summary>
        public static void ShowRewarded(Action<bool> done)
        {
            if (provider == null || !provider.RewardedReady) { done?.Invoke(false); return; }
            // a rewarded ad also counts as an ad break: no interstitial right after it
            lastShown = Time.realtimeSinceStartup;
            provider.ShowRewarded(done);
        }
    }

    public interface IAdProvider
    {
        void Init();
        bool InterstitialReady { get; }
        bool RewardedReady { get; }
        void ShowInterstitial();
        void ShowRewarded(Action<bool> done);
    }
}
