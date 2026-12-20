# Google Mobile Ads Unity plugin

`GoogleMobileAds-v11.6.0.unitypackage` is the official Google Mobile Ads Unity plugin
(https://github.com/googleads/googleads-mobile-unity, Apache License 2.0, see `LICENSE-GoogleMobileAds.txt`).

You do not need to import it yourself: when the project is opened, `Assets/Editor/AdsSetup.cs`

1. imports this package if the plugin is not in the project yet,
2. writes the AdMob app IDs from `Assets/Resources/WebExport/data.json` (`ads.android.appId`, `ads.ios.appId`)
   into the plugin's settings (`Assets/GoogleMobileAds/Resources/GoogleMobileAdsSettings.asset`), and
3. sets the scripting define `GOOGLE_MOBILE_ADS` for Android and iOS, which turns on `AdMobBridge`.

The same steps can be run from the menu **Supermarket → Setup Ads**.
In the editor and in desktop builds the game runs without ads.
