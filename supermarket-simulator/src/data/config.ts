// Game balance and monetization settings. Tweak numbers here.

export const CONFIG = {
  /** Game minutes per real second while the store is open (≈10 real minutes per business day). */
  minutesPerSecond: 1.45,
  /** Faster clock after closing time. */
  nightMinutesPerSecond: 3.5,
  /** Player energy */
  energyDrainPerMin: 0.05,
  energyRunDrain: 0.12,
  energyCarryDrain: 0.04,
  /** Monthly-ish fixed costs (paid daily) */
  rentPerPlot: 9,
  rentPerRoom: 5,
  insurancePerDay: 4,
  electricityPrice: 0.22,
  waterPerCustomer: 0.015,
  /** Corporate tax paid every 7 days on positive weekly profit */
  taxRate: 0.2,
  loanInterestDaily: 0.008,
  bankruptcyDays: 3,
  bankruptcyThreshold: -500,
  /** Delivery */
  deliveryFee: 3,
  expressFee: 15,
  standardDeliveryMin: 45,
  expressDeliveryMin: 10,
  /** Customers */
  baseCustomersPerHour: 7,
  maxQueuePatienceSec: 75,
  recyclingPerBox: 0.1,
  balePrice: 6,
};

/**
 * Advertising (AdMob, https://admob.google.com). Android uses the game's own ad units.
 * iOS still uses Google's official TEST ids: create an iOS app in AdMob and put its ids here before the App Store release.
 */
export const ADS = {
  enabled: true,
  android: {
    /** Real ads. Never tap your own ads: AdMob can close the account for invalid clicks. */
    testing: false,
    appId: 'ca-app-pub-2019570815145439~4009444371', // also in android/app/src/main/res/values/strings.xml
    interstitial: 'ca-app-pub-2019570815145439/3585551351',
    rewarded: 'ca-app-pub-2019570815145439/2313219321',
  },
  ios: {
    testing: true,
    appId: 'ca-app-pub-3940256099942544~1458002511', // also in ios/App/App/Info.plist (GADApplicationIdentifier)
    interstitial: 'ca-app-pub-3940256099942544/4411468910',
    rewarded: 'ca-app-pub-3940256099942544/1712485313',
  },
  /** Target number of interstitial ads per hour of play (shown only at natural breaks). */
  interstitialsPerHour: 10,
  /** Never show two interstitials closer than this (seconds). 3600 / 10 = 360 s. */
  minSecondsBetween: 360,
  /** No interstitial during the first minutes of a session. */
  firstAdAfterSeconds: 150,
  /** Short "Ad break" countdown before an interstitial (Google recommends warning the player). */
  countdownSeconds: 3,
  /** Rewarded ad payouts */
  rewardCashBase: 120,
  rewardCashPerLevel: 35,
  rewardEnergy: 60,
  rewardCooldownSec: 120,
};
