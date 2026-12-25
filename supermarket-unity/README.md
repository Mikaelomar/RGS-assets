# Supermarket Life – Unity-versio

Tämä on Supermarket Life -pelin Unity-versio, jossa on aidon näköiset ihmiset. Kaikki pelin tiedot tulevat selainversiosta
(`supermarket-simulator/`): tuotteet, kalusteet, kaupan pohjapiirros, tasot ja hinnat. Selainversion pelin
toiminnot on siirretty tähän kokonaan, ja tämä versio julkaistaan Google Playhin (versio 2.0.0, versionCode 100).

## 1. Mitä tarvitset

- **Unity Hub** ja **Unity 6 LTS**. Asenna Unity Hubin *Installs*-sivulta uusin Unity 6 LTS -versio (6000.x).
  Uusin versio on tärkeä, koska Google Play vaatii uusimman Android-version tuen (target API) ja 16 kt:n muistisivut.
- Lisää Unityn asennukseen moduuli **Android Build Support** ja sen alta **OpenJDK** ja **Android SDK & NDK Tools**.
  **iOS Build Support** tarvitaan vain, jos teet iPhone-version (vaatii Macin).
- **Git**, jolla projekti haetaan.
- Testaukseen Android-puhelin ja USB-kaapeli. Laita puhelimessa päälle **Kehittäjäasetukset → USB-vianetsintä**.
- Internet-yhteys ensimmäisellä avauskerralla, koska mainos-lisäosa hakee Androidin riippuvuudet.

## 2. Projektin haku ja avaaminen

```
git clone https://github.com/mikaelomar/rgs-assets.git
cd rgs-assets
git checkout claude/supermarket-simulator-game-w6q06f
```

Myöhemmin uusimman version saa komennolla `git pull` samassa kansiossa.

1. Valitse Unity Hubissa **Add → Add project from disk** ja valitse kansio `rgs-assets/supermarket-unity`.
   Jos Hub kysyy editoriversiota, valitse asentamasi Unity 6.
2. Ensimmäinen avaus kestää 5–15 minuuttia, koska Unity tuo hahmot, mallit ja tekstuurit. Sen aikana tapahtuu automaattisesti:
   - **Projektin asetukset**: paketin nimi `com.supermarketlife.sim`, versio, vaakanäyttö, IL2CPP, ARM64, Linear-värit
     ja kohtaus `Assets/Scenes/Main.unity`.
   - **Mainokset**: Google Mobile Ads -lisäosa (`Tools/Ads`) tuodaan projektiin, AdMob-tunnukset kirjoitetaan sen
     asetuksiin, ja lisäosa asentaa Package Managerilla *External Dependency Managerin*.
3. Jos Unity kysyy **"Unity has to restart once…"**, valitse **Restart Unity now**. Ilman uudelleenkäynnistystä peli
   ei lue näppäimistöä eikä kosketusta.
4. Jos jokin muu ikkuna kysyy jotain mainos-lisäosasta (esim. *Enable Android Auto-resolution?*), valitse **Enable** tai **Yes**.
5. Avaa `Assets/Scenes/Main.unity` ja paina **Play**.

Asetukset voi ajaa uudelleen valikosta **Supermarket → Setup Project**, ja mainokset kohdasta **Supermarket → Setup Ads**.
Editorissa peli toimii ilman mainoksia.

### Jos Console-ikkunassa on punaisia virheitä

- Paina Consolessa **Clear**. Jos virhe jää näkyviin, ota siitä kuvakaappaus ja lähetä se Claudelle.
- Virheitä *"GoogleMobileAds… could not be found"* tulee, jos mainos-lisäosan tuonti jäi kesken. Aja **Supermarket → Setup Ads**
  ja odota, että Unity kääntää skriptit uudelleen.
- Jos peli ei liiku: **Edit → Project Settings → Player → Other Settings → Active Input Handling = Both**, ja käynnistä Unity uudelleen.

## 2b. Pelin testaus puhelimella

1. Kytke puhelin USB:llä ja hyväksy puhelimessa USB-vianetsintä.
2. Valitse **Supermarket → Build Android APK (test on a phone)**. Valmis tiedosto on
   `Builds/SupermarketLife-2.0.0-test.apk`.
3. Asenna se: **File → Build Profiles** (tai *Build Settings*) → Android → **Run Device** = puhelimesi → **Build And Run**,
   tai kopioi APK puhelimeen ja avaa se.

Testi-APK toimii kuten julkaisuversio, mutta se näyttää aina **Googlen testimainoksia**.
Älä koskaan klikkaa omia oikeita mainoksiasi, koska AdMob voi sulkea tilin. Siksi testaa vain testi-APK:lla.

Komentoriviltä (ilman Unityn ikkunaa) samat käännökset tehdään kahdessa ajossa, jotka on kuvattu tiedoston
`Assets/Editor/BatchTools.cs` alussa: ensin `BatchTools.Prepare` yhdessä `-importPackage`-valinnan kanssa, sitten
`AndroidBuild.BuildApk` (testi) tai `AndroidBuild.BuildAab` (Google Play).

## 3. Julkaisu Google Playhin

Play Consolen vaiheet (tili, kauppasivu, sovelluksen sisältö, 12 testaajan suljettu testi 14 päivän ajan, julkaisu)
ovat tiedostossa [`supermarket-simulator/JULKAISU.md`](../supermarket-simulator/JULKAISU.md). Kauppasivun tekstit, kuvat ja
lomakkeiden vastaukset ovat kansiossa `supermarket-simulator/store/`. Julkaisupaketti tehdään nyt tästä Unity-projektista:

1. **Lähetysavain (upload key), vain kerran**:
   - Jos sinulla on jo aiemmin saatu `upload-key.jks` salasanoineen, kopioi se kansioon `supermarket-unity/Keystore/` ja
     tee tiedosto `supermarket-unity/keystore.properties` (malli on alla).
   - Muussa tapauksessa valitse **Supermarket → Create Upload Key (once)**. Se tekee tiedostot `Keystore/upload-key.jks` ja
     `keystore.properties` projektikansioon.
   - **Tallenna kumpikin tiedosto kahteen turvalliseen paikkaan** (esim. USB-tikku ja oma pilvikansio). Jokainen päivitys
     allekirjoitetaan samalla avaimella. Ne eivät mene GitHubiin (`.gitignore`).

   ```
   storeFile=Keystore/upload-key.jks
   storePassword=salasana
   keyAlias=upload
   keyPassword=salasana
   ```
2. **Supermarket → Build Android App Bundle (Google Play)**. Valmis paketti on `Builds/SupermarketLife-2.0.0.aab`.
   Siinä on oikeat AdMob-mainokset.
3. Lataa `.aab` Play Consoleen (ensin suljettuun testiin, katso `JULKAISU.md`).

Päivityksiin nosta `AndroidBuild.cs`-tiedostossa `Version` (esim. 2.0.1) ja `VersionCode` (esim. 101), ja tee uusi paketti.

## 4. Ohjaus

| | Tietokone | Puhelin |
|---|---|---|
| Kävely | W A S D tai nuolinäppäimet | vedä näytön vasemmalla puolella |
| Juoksu | Shift | RUN-nappi |
| Katselu | klikkaa peliä ja liikuta hiirtä (Esc vapauttaa hiiren) | vedä näytön oikealla puolella |
| Käytä / toinen toiminto / pudota | E (tai hiiri) / F / Q | toimintonapit oikealla |
| Moppi | T | MOP-nappi |
| Rakennustila (siirrä, käännä, myy kalusteita) | B, käännä R, myy X | 🏗-nappi |
| Hallintasovellus (tilaukset, hinnat, henkilökunta, laajennukset) | Tab | APP-nappi |
| Kauppa auki / kiinni | CLOSED / OPEN -kyltti vasemmalla ylhäällä tai kyltti ovella | sama |
| Valikko (tallennus, lataus, asetukset, ohjeet) | Esc | ☰-nappi oikealla ylhäällä |

## 5. Mitä pelissä on

- **Kauppa ja kaupunki**: lasinen julkisivu, automaattiovet, varasto, takahuoneet, katu, liikenne, päivä ja yö,
  sade, lumi ja joulun aika (20.11.–6.1.), myös joulukoristeet.
- **Aidon näköiset ihmiset**: 25 Microsoft Rocketbox -hahmoa liikekaappausanimaatioineen. Mukana asiakkaat ostoslistoineen
  ja tunnelmineen, jonot, valitukset, myymälävarkaat, jalankulkijat ja henkilökunta.
- **Kaupan työt**:
  - Tilaukset ja kuorma-auton toimitukset, laatikot, hyllytys, varastohyllyt, hinnat ja alennukset sekä vanhentuneet tuotteet.
  - Kassa: skannaus, korttimaksu, käteinen ja vaihtorahat, kupongit, palautukset, kuitit ja itsepalvelukassat.
  - Siivous: lika, läikät, roskat, roska-astiat, wc:t ja kylmälaitteiden lasit.
  - Sähkö ja kylmälaitteiden lämpötilat, rikkoutumiset ja korjaukset.
  - Leipomon uuni, lavat, lavansiirtovaunu ja ajettava trukki.
- **Kehitys**:
  - Tasot 1–500 palkintoineen.
  - Henkilökunta: kassat, hyllyttäjät, siivoojat, vartijat, teknikot ja esimiehet. He tarvitsevat taukotilan ja ylennyksiä.
  - Tontit ja huoneet, tuotelisenssit, päivitykset ja lainat.
  - Markkinointi, tapahtumat ja päivittäiset tehtävät, aloitusopastus (Mike) ja päivän lopun tilinpäätös laskuineen.
- **Äänet**: kaupan oma musiikki (kaksi rauhallista kappaletta kaupan kaiuttimista, ulkona hiljaisempana), ohi ajavat
  autot, linnut, sade, kylmälaitteiden hurina ja tehosteäänet.
- **Tallennus**: automaattinen tallennus ja 3 tallennuspaikkaa.
- **Asetukset**: grafiikan laatu (AUTO, LOW, MEDIUM, HIGH), katsomisnopeus, y-akselin kääntö, näkökenttä, pään heilunta,
  äänet, musiikki, värinä, sesonkitapahtumat ja FPS-näyttö.
- **Valikko**: ohjeet (HOW TO PLAY) ja tekijätiedot (CREDITS).
- **Mainokset (AdMob)**:
  - Välimainoksia näytetään vain taukokohdissa, enintään noin 10 tunnissa, ja ennen jokaista on 3 sekunnin laskuri.
  - Vapaaehtoisista palkintomainoksista saa rahaa tai energiaa.
  - Peli on yli 13-vuotiaille (kaupassa myydään olutta ja siideriä), joten mainokset rajataan nuorille sopiviin (T).
  - EU:ssa näytetään suostumuslomake (Google UMP), ja valikossa on PRIVACY SETTINGS.

## 6. Rakenne

- `Assets/Scripts/Core`: JSON-lukija, pelidata, koordinaattimuunnokset (selain ↔ Unity), materiaalit, mallien lataus
  ja Unity-versioiden erot (`Compat`).
- `Assets/Scripts/World`: kauppa (`Store`), kaupunki (`City`), päivä ja yö (`DayNight`) sekä sää (`Weather`).
- `Assets/Scripts/Game`: käynnistys ja pelisilmukka (`GameRoot`), pelin tila ja tallennus, talous, pelaaja ja ohjaus.
  Mukana myös kalusteet, hyllyt, laatikot, tilaukset, asiakkaat, kassat, henkilökunta, siivous, sähkö, tapahtumat,
  markkinointi, laajennukset, tehtävät, opastus, leipomo, lavat, trukki, rakennustila, mainokset, grafiikan laatu ja värinä.
- `Assets/Scripts/Characters`: hahmot (`CharacterLibrary`) ja animaatiot (`HumanAnimator`, `RbAnimPack`).
- `Assets/Scripts/UI`: yläpalkki, valikot ja ikkunat (`Hud`), hallintasovellus (`PhoneApp`), kassanäyttö (`RegisterUi`),
  ilmoitukset ja emojit.
- `Assets/Editor`: projektin asetukset (`ProjectSetup`), mainokset (`AdsSetup`), Android-paketit ja lähetysavain
  (`AndroidBuild`) sekä hahmojen ja tekstuurien tuontiasetukset.
- `Assets/Resources/WebExport`: selainversiosta viety data (`data.json`), mallit ja tekstuurit.
- `Assets/Resources/Characters`: hahmot, niiden tekstuurit, `characters.json` ja animaatiot (`anims.bytes`).
- `Assets/Resources/Shaders`, `Fonts`, `UI`: varjostimet, fontit ja emojikuvat.
- `Assets/Resources/Music`: kaupan musiikki (Ogg Vorbis, soitetaan suoratoistona).
- `Assets/Resources/Announcements`: kaupan kuulutukset (Ogg Vorbis, teksteinä `Tools/Audio/announcements.txt`).
- `Tools/Ads`: Google Mobile Ads -lisäosa. `Tools/Characters`: työkalut hahmojen tekoon Rocketbox-kirjastosta.
  `Tools/UI`: emojikuvien teko. `Tools/Audio/make_store_music.py`: kaupan musiikin sävellys ja teko
  (FluidSynth ja Fluid R3 -äänipankki). `Tools/Audio/make_announcements.ps1`: kuulutusten teko
  (sherpa-onnx ja Kokoro-puheääni, ilman verkkoyhteyttä).

Selainversion koordinaatit säilyvät koodissa sellaisinaan: Unity-sijainti on (x, y, −z) ja kääntökulma −ry.

## 7. Datan päivittäminen

Jos selainversion tuotteet, kalusteet tai mallit muuttuvat, aja `supermarket-simulator`-kansiossa:

```
npx vite --config tools/trailer/vite.trailer.config.mjs &
node tools/export-unity.mjs
```

Hahmojen ja animaatioiden lisääminen: katso `Tools/Characters/README.md`.

## 8. Lisenssit

- Fontit Lilita One ja Nunito: SIL Open Font License 1.1 (`Assets/Resources/Fonts/*-OFL.txt`).
- Hahmot ja animaatiot: Microsoft Rocketbox Avatar Library, MIT-lisenssi, Copyright (c) 2020 Microsoft
  (`Assets/Resources/Characters/ROCKETBOX-LICENSE.txt`).
- Emojikuvat: Noto Color Emoji, Apache License 2.0 (`Assets/Resources/UI/NOTO-EMOJI-LICENSE.txt`).
- Google Mobile Ads Unity -lisäosa: Apache License 2.0 (`Tools/Ads/LICENSE-GoogleMobileAds.txt`).
- Musiikin soitinäänet: Fluid R3 -äänipankki, MIT-lisenssi, Copyright (c) 2000-2002, 2008 Frank Wen
  (`Assets/Resources/Music/FLUID-R3-LICENSE.txt`).
- Kuulutusten puheäänet: Kokoro-82M (hexgrad), Apache License 2.0, sherpa-onnx-muodossa
  (kokoro-multi-lang-v1_0).
