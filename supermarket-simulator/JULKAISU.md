# Pelin julkaisu – vaihe vaiheelta

Tämä ohje vie **Supermarket Life Simulatorin** Google Playhin (Android) ja App Storeen (iPhone).
Kaikki tiedostot, joihin ohje viittaa, ovat tässä kansiossa (`store/`) tai saat ne Claudelta (julkaisupaketti, traileri).

> **Tärkeää ensin:** julkaisu tehdään aina **omalla nimelläsi ja omilla tileilläsi**. Claude ei voi luoda kehittäjätiliä, maksaa maksuja tai vahvistaa henkilöllisyyttäsi. Kaikki muu on valmiina: peli, allekirjoitettu Android-paketti, tekstit, kuvat, video ja vastaukset lomakkeisiin.

> **Unity-versio (2.0.0):** Google Playhin julkaistaan nyt Unity-versio, jossa on aidon näköiset ihmiset. Sen julkaisupaketti `SupermarketLife-2.0.0.aab` tehdään Unityssä. Ohjeet ovat tiedostossa [`supermarket-unity/README.md`](../supermarket-unity/README.md), kohta 3. Tämän ohjeen muut vaiheet (tili, AdMob, kauppasivu, sovelluksen sisältö, suljettu testi ja julkaisu) ovat samat. Paketin nimi on sama (`com.supermarketlife.sim`).

---

## Mitä tarvitset

| | Android (Google Play) | iPhone (App Store) |
|---|---|---|
| Tili | Google Play Console | Apple Developer Program |
| Hinta | 25 $ kertamaksu | 99 $ vuodessa |
| Kone | riittää selain (myös puhelin, mutta tietokone on helpompi) | **Mac + Xcode** tai pilvipalvelu (esim. Codemagic) |
| Mainostulot | AdMob-tili (ilmainen) | sama AdMob-tili |
| Aika | n. 1 h täyttämistä + **14 päivän testijakso** (uudet henkilötilit) + tarkastus | n. 2 h + tarkastus 1–3 päivää |

---

## Vaihe 1 – Google Play Console -tili

1. Mene osoitteeseen <https://play.google.com/console/signup> ja kirjaudu Google-tililläsi.
2. Valitse tilityypiksi **Henkilökohtainen** (Personal), ellei sinulla ole yritystä.
3. Maksa 25 $ ja tee **henkilöllisyyden vahvistus** (passi tai henkilökortti). Vahvistus voi kestää muutaman päivän.
4. Vahvista myös puhelinnumero ja sähköposti, jotka Google pyytää.

## Vaihe 2 – AdMob ja omat mainostunnukset ✅ (valmis)

Pelissä on nyt Googlen **testimainokset**. Niistä ei tule rahaa.

1. Luo tili osoitteessa <https://admob.google.com>.
2. **Apps → Add app → Android → "Is the app listed on a supported app store?" → No** (lisäät kauppalinkin myöhemmin). Nimi: *Supermarket Life Simulator*.
3. Luo sovellukselle kaksi mainosyksikköä: **Interstitial** ja **Rewarded**.
4. ✅ Tehty: pelin omat tunnukset (App ID, Interstitial ja Rewarded) ovat pelissä (Unity: `Assets/Resources/WebExport/data.json`, kohta `ads.android`; selainversio: `src/data/config.ts`), ja testitila on pois päältä Androidilla. Julkaisupaketti näyttää oikeita mainoksia, Clauden tekemä testi-APK aina Googlen testimainoksia.
5. **Tee tämä ennen julkaisua:** AdMobissa **Privacy & messaging → European regulations (GDPR) → Create message** → valitse sovellus *Supermarket Life Simulator* → kielet English (ja halutessasi suomi) → **Publish**. Ilman tätä viestiä EU:n pelaajille näytetään vain rajoitettuja mainoksia. Peli näyttää viestin automaattisesti ja valikossa on **PRIVACY SETTINGS**, jolla pelaaja voi muuttaa valintaansa.
6. Kun peli on kaupassa, lisää AdMobiin kauppalinkki (**App settings → Link to app store**).

> Voit julkaista pelin myös ensin testimainoksilla ja vaihtaa tunnukset päivityksessä. Testimainoksista ei kuitenkaan makseta mitään.

## Vaihe 3 – Tietosuojaseloste nettiin ✅ (valmis)

Google ja Apple vaativat julkisen osoitteen tietosuojaselosteelle (pelissä on mainoksia). Seloste on valmiina nimellä **Supermarket Life Games** ja tukiosoitteella **surchi.mikael@gmail.com**.

Käytä Play Consolessa tätä osoitetta (toimii heti, julkinen GitHub-sivu):

**https://github.com/mikaelomar/rgs-assets/blob/claude/supermarket-simulator-game-w6q06f/supermarket-simulator/store/privacy-policy.md**

> Älä poista GitHubista haaraa `claude/supermarket-simulator-game-w6q06f`, koska osoite on sen alla.

*Valinnainen, siistimpi osoite:* GitHubissa avaa **rgs-assets → Settings → Pages**, valitse kohtaan *Source* **Deploy from a branch**, haaraksi **claude/supermarket-simulator-game-w6q06f** ja kansioksi **/docs**, ja paina **Save**. Muutaman minuutin päästä seloste näkyy osoitteessa
**https://mikaelomar.github.io/rgs-assets/privacy-policy.html**

## Vaihe 4 – Luo peli Play Consoleen

1. Play Console → **Create app**.
2. Nimi **Supermarket Life Simulator**, oletuskieli **English (United States)**, **Game**, **Free**.
3. Hyväksy ohjelmakäytännöt ja vientisäännöt → **Create app**.

## Vaihe 5 – Kauppasivu (Store listing)

**Grow → Store presence → Main store listing**

| Kenttä | Mistä |
|---|---|
| App name, Short description, Full description | `store/listing-en.md` |
| App icon (512 × 512) | `store/graphics/icon-512.png` |
| Feature graphic (1024 × 500) | `store/graphics/feature-graphic.png` |
| Phone screenshots (Google sallii 2–8 kpl) | `store/graphics/screenshots/` kuvat **01–08**. Joulukuussa voit vaihtaa jonkin niistä kuvaan `09_christmas`. Ilman tekstejä: `SupermarketLife-kauppakuvat.zip` → `android-no-text` |
| Tablet screenshots (7" ja 10", vapaaehtoinen) | samat kuvat, enintään 8 kpl / koko |
| Video | trailerin YouTube-linkki (lataa `trailer_16x9.mp4` YouTubeen, näkyvyys *Julkinen* tai *Listaamaton*) |

Lisää suomenkielinen kuvaus kohdasta **Manage translations** (`store/listing-fi.md`).
Kategoria: **Simulation**. Yhteystiedot: sähköpostisi.

## Vaihe 6 – Sovelluksen sisältö (App content)

Täytä kaikki **Policy → App content** -kohdat. Valmiit vastaukset ovat tiedostossa **`store/app-content-answers.md`**:
tietosuojaseloste, mainokset (kyllä), käyttöoikeus, ikäluokitus, kohdeyleisö (13+), tietoturva (Data safety), mainostunnus ja muut ilmoitukset.

## Vaihe 7 – Suljettu testi (pakollinen uusille henkilötileille)

Google vaatii nykyään, että marraskuun 2023 jälkeen luoduilla henkilökohtaisilla kehittäjätileillä peliä testaa **vähintään 12 testaajaa yhtäjaksoisesti 14 päivän ajan** ennen kuin saat julkaista sen kaikille.

1. **Test and release → Testing → Closed testing → Create track** (tai käytä valmista *Alpha*-raitaa).
2. **Testers**: luo sähköpostilista ja lisää vähintään 12 ihmisen Google-tilin sähköpostit (kaverit, perhe). Voit käyttää myös Google-ryhmää.
3. **Create new release** → lataa **`SupermarketLife-2.0.0.aab`** (Unityssä tehty, kansio `supermarket-unity/Builds/`) → julkaisutiedot tiedostosta `store/listing-en.md` → **Review release → Start rollout**.
4. Jaa testaajille **liittymislinkki** (Join on Android / web). Heidän pitää hyväksyä kutsu ja asentaa peli Play Kaupasta.
   Jos omassa puhelimessasi on Clauden asentama testiversio, poista se ensin (**Asetukset → Sovellukset → Supermarket Life Simulator → Poista asennus**), muuten Play Kauppa ei voi asentaa peliä.
5. Kun 14 päivää on kulunut, valitse **Dashboard → Apply for production** ja vastaa muutamaan kysymykseen testauksesta.

> Jos tilisi on yritystili tai luotu ennen marraskuuta 2023, voit ohittaa tämän ja julkaista suoraan tuotantoon.

## Vaihe 8 – Julkaisu kaikille (Production)

1. **Test and release → Production → Countries/regions**: valitse maat (esim. kaikki).
2. **Create new release** → lisää sama `.aab` (tai **Promote release** suljetusta testistä) → **Start rollout to Production**.
3. Google tarkastaa pelin, yleensä muutamassa tunnissa tai päivässä (uusilla tileillä joskus jopa viikon). Saat sähköpostin, kun peli on Play Kaupassa.

## Allekirjoitusavain – säilytä tarkasti!

Julkaisupaketin `.aab` on allekirjoitettu **lähetysavaimella** (`upload-key.jks`). Unity-version avain tehtiin tietokoneellesi: se on Unity-projektin kansiossa `Keystore` (salasanat tiedostossa `keystore.properties`), ja varmuuskopio on kansiossa **Tiedostot → SupermarketLife-julkaisuavain** (ohje `LUE-MINUT.txt`). Ensimmäinen Play Consoleen ladattu paketti määrää, mikä avain on lähetysavain. Selainversion vanhaa avainta (`SupermarketLife-upload-key.zip`) ei enää tarvita.

- **Tallenna se kahteen turvalliseen paikkaan** (esim. oma pilvikansio ja USB-tikku). Jokainen tuleva päivitys allekirjoitetaan samalla avaimella.
- Älä jaa avainta tai salasanoja kenellekään äläkä lisää niitä GitHubiin (ne ovat `.gitignore`-tiedostossa).
- Play Console hallinnoi lopullista **sovelluksen allekirjoitusavainta** (*Play App Signing*, oletuksena päällä). Jos lähetysavain katoaa, voit pyytää uutta Play Consolessa: **Setup → App signing → Request upload key reset**.
- Halutessasi voit vaihtaa sovelluksen tunnisteen (`com.supermarketlife.sim`) omaksesi, esim. `fi.sinunnimi.supermarket`, **ennen ensimmäistä latausta**. Myöhemmin sitä ei voi muuttaa. Kerro Claudelle, niin hän vaihtaa sen ja tekee uuden paketin.

## Vaihe 9 – iPhone (App Store)

iOS-version kääntäminen vaatii Applen työkalut. **Unity-versiossa:** avaa projekti Unityssä Macilla → **File → Build Profiles → iOS → Build** → avaa syntynyt Xcode-projekti ja jatka alla olevasta kohdasta 4. Luo ensin AdMobiin iOS-sovellus ja sen mainosyksiköt, ja vaihda ne `data.json`-tiedostoon (`ads.ios`), koska iOS käyttää nyt testimainoksia. Selainversion vaihtoehdot:

**A) Oma tai lainattu Mac**
1. Liity Apple Developer Programiin: <https://developer.apple.com/programs/> (99 $/v).
2. Asenna Xcode (Mac App Store).
3. Kloonaa projekti, sitten `cd supermarket-simulator && npm install && npm run ios:open`.
4. Xcodessa: **Signing & Capabilities → Team** = oma tilisi, **Bundle Identifier** = esim. `fi.sinunnimi.supermarket`.
5. **Product → Archive → Distribute App → App Store Connect → Upload**.
6. App Store Connectissa (<https://appstoreconnect.apple.com>) luo sovellus, liitä tekstit (`store/listing-en.md`), kuvakaappaukset (`SupermarketLife-kauppakuvat.zip` → kansiot `iphone-6.9` ja `ipad-13`), App Privacy -vastaukset (`store/app-content-answers.md`) ja lähetä tarkastukseen.

**B) Ilman Macia: pilvipalvelu**
Esim. **Codemagic** (<https://codemagic.io>, ilmainen kiintiö) osaa kääntää Capacitor-projektin GitHubista ja lähettää sen App Store Connectiin. Tarvitset silti Apple Developer -tilin. Claude voi tehdä valmiin `codemagic.yaml`-tiedoston, kun tili on olemassa.

## Päivitykset myöhemmin

1. Pyydä Claudelta muutokset. Hän nostaa versionumeron (`versionCode`) ja tekee uuden `.aab`-paketin.
2. Play Console → **Production → Create new release** → lataa uusi `.aab` → julkaisutiedot → **Rollout**.

## Mainostulot – vinkit

- **Älä koskaan klikkaa oman pelisi mainoksia** äläkä pyydä kavereita tekemään niin. AdMob tunnistaa sen ja voi sulkea tilin. Pyydä testaajia pelaamaan normaalisti.
- Välimainoksia näytetään vain taukokohdissa (ei ensimmäisen päivän opastuksen aikana, ensimmäinen aikaisintaan 2,5 min pelin alusta, vähintään 6 min välein, enintään 10 tunnissa; Unity: `data.json`, kohta `ads`). Liian tiheät mainokset voivat johtaa AdMobin rajoituksiin ja huonoihin arvosteluihin.
- Oikeita mainoksia voi tulla vähän tai ei ollenkaan, ennen kuin peli on julkaistu ja liitetty AdMobiin (vaihe 2, kohta 6). Se on normaalia.
- Palkintomainokset (vapaaehtoiset) tuottavat yleensä parhaiten ja pelaajat pitävät niistä.
- Kun sinulla on verkkosivu, lisää siihen AdMobin antama **app-ads.txt**-tiedosto (parantaa mainostuloja).
