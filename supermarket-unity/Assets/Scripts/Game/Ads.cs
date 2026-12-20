// Ads at natural breaks (port of the web version's ads.ts). Interstitials only at calm moments (after a register
// shift, after the day summary), at most `perHour` an hour, never two within `minGap` seconds and not in the
// first minutes; a short "Ad in 3…" countdown comes first. Rewarded ads only when the player asks for one
// (free cash, energy). The AdMob calls live in AdMobBridge, compiled when the Google Mobile Ads plugin is in
// the project; without it (the editor, a desktop build) no ads are shown and rewarded offers are hidden.
using System;
using UnityEngine;

namespace Supermarket
{
    public interface IAdProvider
    {
        void Init();
        void Tick(float dt);
        bool InterstitialReady { get; }
        bool RewardedReady { get; }
        bool Showing { get; }
        bool PrivacyOptionsRequired { get; }
        void ShowPrivacyOptions();
        void ShowInterstitial();
        void ShowRewarded(Action<bool> done);
    }

    public static class Ads
    {
        public static int perHour = 10;
        public static float minGap = 360, firstAfter = 150, countdown = 3, rewardCooldown = 120;
        public static float rewardCashBase = 120, rewardCashPerLevel = 35, rewardEnergy = 60;
        static float lastShown = -9999, lastReward = -9999, hourStart, countdownLeft = -1;
        static int shownThisHour;
        static bool enabled = true;

        /// <summary>The ad SDK (null = no ads in this build).</summary>
        public static IAdProvider provider;

        static float Now => Time.realtimeSinceStartup;

        public static void Init()
        {
            var a = Data.ads;
            if (a != null)
            {
                enabled = a["enabled"].B(true);
                perHour = Mathf.RoundToInt(a["interstitialsPerHour"].F(10));
                minGap = a["minSecondsBetween"].F(360);
                firstAfter = a["firstAdAfterSeconds"].F(150);
                countdown = a["countdownSeconds"].F(3);
                rewardCashBase = a["rewardCashBase"].F(120);
                rewardCashPerLevel = a["rewardCashPerLevel"].F(35);
                rewardEnergy = a["rewardEnergy"].F(60);
                rewardCooldown = a["rewardCooldownSec"].F(120);
            }
            hourStart = Now;
            if (!enabled) return;
#if GOOGLE_MOBILE_ADS && !UNITY_EDITOR
            provider = new AdMobBridge();
#endif
            try { provider?.Init(); }
            catch (Exception e)
            {
                Debug.LogException(e);
                provider = null;
            }
        }

        /// <summary>An ad covers the game, or the countdown to one is running (the game waits).</summary>
        public static bool Busy => countdownLeft > 0 || (provider != null && provider.Showing);
        public static float CountdownLeft => countdownLeft;

        public static void Tick(float dt)
        {
            provider?.Tick(dt);
            if (countdownLeft > 0)
            {
                countdownLeft -= Time.unscaledDeltaTime;
                if (countdownLeft <= 0)
                {
                    countdownLeft = -1;
                    if (provider != null && provider.InterstitialReady)
                    {
                        lastShown = Now;
                        shownThisHour++;
                        provider.ShowInterstitial();
                    }
                }
            }
        }

        /// <summary>A natural break: an interstitial is shown (after a short countdown) if one is due.</summary>
        public static void Break(string reason)
        {
            float now = Now;
            if (now - hourStart > 3600)
            {
                hourStart = now;
                shownThisHour = 0;
            }
            if (countdownLeft > 0 || now < firstAfter || now - lastShown < minGap || shownThisHour >= perHour) return;
            // no interruptions while the tutorial shows the first day
            var root = GameRoot.I;
            if (root != null && root.state != null && !root.state.tutorialDone) return;
            if (provider == null || !provider.InterstitialReady) return;
            countdownLeft = Mathf.Max(0.01f, countdown);
        }

        // ------------------------------------------------------------------ rewarded
        public static bool RewardedReady => provider != null && provider.RewardedReady && Now - lastReward >= rewardCooldown;

        public static double RewardCash(int level) => Math.Round(rewardCashBase + rewardCashPerLevel * Mathf.Max(0, level - 1));

        /// <summary>A rewarded ad the player asked for; done(true) when the reward was earned.</summary>
        public static void ShowRewarded(Action<bool> done)
        {
            if (!RewardedReady)
            {
                done?.Invoke(false);
                return;
            }
            // a rewarded ad also counts as an ad break: no interstitial right after it
            lastShown = Now;
            provider.ShowRewarded(ok =>
            {
                if (ok) lastReward = Now;
                done?.Invoke(ok);
            });
        }

        public static bool PrivacyOptionsRequired => provider != null && provider.PrivacyOptionsRequired;
        public static void ShowPrivacyOptions() => provider?.ShowPrivacyOptions();
    }
}
