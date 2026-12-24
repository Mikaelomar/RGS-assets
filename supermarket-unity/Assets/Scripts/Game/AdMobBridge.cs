// AdMob through the Google Mobile Ads Unity plugin (compiled only when the plugin is in the project: the
// editor script AdsSetup sets GOOGLE_MOBILE_ADS). First the consent form (GDPR, Google UMP), then the SDK,
// then one interstitial and one rewarded ad are kept loaded; a failed load is retried with a growing delay.
// The game is made for children (Google Play Families policy): every ad request gets the child age treatment,
// ads are limited to the G rating (suitable for all ages), and the advertising ID is never sent (the AD_ID
// permission is removed from the app by the editor script KidsManifest).
#if GOOGLE_MOBILE_ADS
using System;
using System.Collections.Generic;
using GoogleMobileAds.Api;
using GoogleMobileAds.Ump.Api;
using UnityEngine;

namespace Supermarket
{
    public class AdMobBridge : IAdProvider
    {
        // Google's official test units: used when the platform's "testing" flag is on in data.json, and always in
        // the test APK (built with SUPERMARKET_TEST_BUILD) and development builds, so the developer never sees or taps
        // the live ads (AdMob policy)
        const string TestInterstitialAndroid = "ca-app-pub-3940256099942544/1033173712";
        const string TestRewardedAndroid = "ca-app-pub-3940256099942544/5224354917";
        const string TestInterstitialIos = "ca-app-pub-3940256099942544/4411468910";
        const string TestRewardedIos = "ca-app-pub-3940256099942544/1712485313";

        string interstitialId, rewardedId;
        InterstitialAd interstitial;
        RewardedAd rewarded;
        bool started, loadingI, loadingR;
        float waitI, waitR, backoffI = 8, backoffR = 8;
        Action<bool> rewardDone;
        bool rewardEarned;
        readonly Queue<Action> mainThread = new Queue<Action>();

        public bool InterstitialReady => interstitial != null && interstitial.CanShowAd();
        public bool RewardedReady => rewarded != null && rewarded.CanShowAd();
        public bool Showing { get; private set; }

        void Post(Action a)
        {
            lock (mainThread) mainThread.Enqueue(a);
        }

        public void Init()
        {
            bool ios = Application.platform == RuntimePlatform.IPhonePlayer;
            var p = Data.ads != null ? Data.ads[ios ? "ios" : "android"] : null;
            bool testing = p == null || p["testing"].B(true) || Debug.isDebugBuild;
#if SUPERMARKET_TEST_BUILD
            testing = true;
#endif
            interstitialId = testing ? (ios ? TestInterstitialIos : TestInterstitialAndroid) : p["interstitial"].S();
            rewardedId = testing ? (ios ? TestRewardedIos : TestRewardedAndroid) : p["rewarded"].S();
            MobileAds.RaiseAdEventsOnUnityMainThread = true;
            // Child replaces the older child-directed and under-age-of-consent tags
            MobileAds.SetRequestConfiguration(new RequestConfiguration
            {
                AgeRestrictedTreatment = AgeRestrictedTreatment.Child,
                MaxAdContentRating = MaxAdContentRating.G,
            });

            // the consent step when the player's region needs one (EU/UK); a child under the age of consent is never
            // asked: ads are then only non-personalized. Ads start once they may be requested.
            var request = new ConsentRequestParameters { TagForUnderAgeOfConsent = true };
            ConsentInformation.Update(request, updateError =>
            {
                Post(() =>
                {
                    if (updateError != null) Debug.LogWarning("Consent info update failed: " + updateError.Message);
                    ConsentForm.LoadAndShowConsentFormIfRequired(formError =>
                    {
                        Post(() =>
                        {
                            if (formError != null) Debug.LogWarning("Consent form: " + formError.Message);
                            if (ConsentInformation.CanRequestAds()) StartSdk();
                        });
                    });
                });
            });
            // consent given in an earlier session: no need to wait for the update
            if (ConsentInformation.CanRequestAds()) StartSdk();
        }

        /// <summary>The "Privacy settings" entry in the menu is needed when the consent form applies.</summary>
        public bool PrivacyOptionsRequired =>
            ConsentInformation.PrivacyOptionsRequirementStatus == PrivacyOptionsRequirementStatus.Required;

        public void ShowPrivacyOptions()
        {
            ConsentForm.ShowPrivacyOptionsForm(err =>
            {
                if (err != null) Post(() => Debug.LogWarning("Privacy options: " + err.Message));
            });
        }

        void StartSdk()
        {
            if (started) return;
            started = true;
            MobileAds.Initialize(_ => Post(() =>
            {
                LoadInterstitial();
                LoadRewarded();
            }));
        }

        public void Tick(float dt)
        {
            while (true)
            {
                Action a;
                lock (mainThread)
                {
                    if (mainThread.Count == 0) break;
                    a = mainThread.Dequeue();
                }
                try { a(); }
                catch (Exception e) { Debug.LogException(e); }
            }
            if (!started) return;
            if (interstitial == null && !loadingI && (waitI -= dt) <= 0) LoadInterstitial();
            if (rewarded == null && !loadingR && (waitR -= dt) <= 0) LoadRewarded();
        }

        void LoadInterstitial()
        {
            if (loadingI || string.IsNullOrEmpty(interstitialId)) return;
            loadingI = true;
            InterstitialAd.Load(interstitialId, new AdRequest(), (ad, error) => Post(() =>
            {
                loadingI = false;
                if (error != null || ad == null)
                {
                    waitI = backoffI;
                    backoffI = Mathf.Min(backoffI * 2, 300);
                    return;
                }
                backoffI = 8;
                interstitial = ad;
                ad.OnAdFullScreenContentClosed += () => Post(() => AfterInterstitial(ad));
                ad.OnAdFullScreenContentFailed += _ => Post(() => AfterInterstitial(ad));
            }));
        }

        void AfterInterstitial(InterstitialAd ad)
        {
            Showing = false;
            Resume();
            ad.Destroy();
            if (interstitial == ad) interstitial = null;
            waitI = 1;
        }

        void LoadRewarded()
        {
            if (loadingR || string.IsNullOrEmpty(rewardedId)) return;
            loadingR = true;
            RewardedAd.Load(rewardedId, new AdRequest(), (ad, error) => Post(() =>
            {
                loadingR = false;
                if (error != null || ad == null)
                {
                    waitR = backoffR;
                    backoffR = Mathf.Min(backoffR * 2, 300);
                    return;
                }
                backoffR = 8;
                rewarded = ad;
                ad.OnAdFullScreenContentClosed += () => Post(() => AfterRewarded(ad));
                ad.OnAdFullScreenContentFailed += _ => Post(() => AfterRewarded(ad));
            }));
        }

        void AfterRewarded(RewardedAd ad)
        {
            Showing = false;
            Resume();
            ad.Destroy();
            if (rewarded == ad) rewarded = null;
            waitR = 1;
            var done = rewardDone;
            rewardDone = null;
            done?.Invoke(rewardEarned);
            rewardEarned = false;
        }

        public void ShowInterstitial()
        {
            if (!InterstitialReady) return;
            Showing = true;
            Pause();
            interstitial.Show();
        }

        public void ShowRewarded(Action<bool> done)
        {
            if (!RewardedReady)
            {
                done?.Invoke(false);
                return;
            }
            Showing = true;
            rewardEarned = false;
            rewardDone = done;
            Pause();
            rewarded.Show(_ => Post(() => rewardEarned = true));
        }

        // the game is silent and still while an ad covers it
        static void Pause() => AudioListener.pause = true;
        static void Resume() => AudioListener.pause = false;
    }
}
#endif
