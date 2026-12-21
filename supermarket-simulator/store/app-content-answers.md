# Vastaukset Play Consolen ja App Store Connectin lomakkeisiin

Nämä ovat valmiit vastaukset Google Playhin julkaistavaan Unity-versioon (2.0.0): ei kirjautumista, ei sovelluksen sisäisiä ostoja, mainokset Google AdMobilla (suostumuslomake Googlen UMP:llä). Pelimoottorin omat analytiikka- ja virheraporttipalvelut (Unity Analytics, Cloud Diagnostics) eivät ole käytössä.
Suluissa on englanninkielinen nimi, jos käytät Play Consolea englanniksi.

---

## Google Play Console → App content (Sovelluksen sisältö)

### Tietosuojakäytäntö (Privacy policy)
https://github.com/mikaelomar/rgs-assets/blob/claude/supermarket-simulator-game-w6q06f/supermarket-simulator/store/privacy-policy.md
(tai GitHub Pagesin osoite, ks. `JULKAISU.md`, vaihe 3).

### Mainokset (Ads)
**Kyllä, sovellus sisältää mainoksia** (Yes, my app contains ads).

### Sovelluksen käyttöoikeus (App access)
**Kaikki toiminnot ovat käytettävissä ilman erityistä pääsyä** (All functionality is available without special access).

### Sisällön ikäluokitus (Content rating, IARC-kyselylomake)
- Luokka (Category): **Game**
- Väkivalta, pelottava sisältö, seksuaalisuus, kiroilu: **Ei**
- Alkoholi/tupakka/huumeet (Controlled substances): **Kyllä – viittauksia alkoholiin**: kaupan hyllyillä myydään olutta ja siideriä tuotteina, niitä ei juoda pelissä. (Valitse "references", ei "use".)
- Uhkapeli, arpajaiset (Gambling / simulated gambling): **Ei**
- Käyttäjien välinen viestintä, käyttäjien tuottama sisältö (Users can interact / share content): **Ei**
- Jakaa käyttäjän sijainnin (Shares location): **Ei**
- Digitaaliset ostot (Digital purchases): **Ei**
- Tulos on luultavasti PEGI 3–12 / ESRB Everyone–Teen alueesta riippuen. Se on ok.

### Kohdeyleisö ja sisältö (Target audience and content)
- Ikäryhmät: **13–15, 16–17 ja 18+** (älä valitse alle 13-vuotiaita: silloin peliin sovellettaisiin Families-ohjelman tiukempia mainossääntöjä, ja kaupassa myydään myös alkoholia).
- Houkutteleeko sovellus lapsia (Appeal to children): **Ei erityisesti**.

### Tietoturva (Data safety)
**Kerääkö tai jakaako sovellus käyttäjätietoja? → Kyllä** (AdMob-mainos-SDK).
- Salataanko tiedot siirron aikana? **Kyllä** (HTTPS).
- Voivatko käyttäjät pyytää tietojen poistoa? **Ei** (pelillä ei ole tiliä eikä palvelinta; mainostunnisteen voi nollata puhelimen asetuksista).

Valitse nämä tietotyypit, jokaiselle **Kerätään: Kyllä** ja **Jaetaan: Kyllä**, ei "käsitellään vain hetkellisesti", ja keräys on **pakollinen** (ei voi kytkeä pois):

| Tietotyyppi | Kohta lomakkeella | Käyttötarkoitukset |
|---|---|---|
| Laitteen tai muut tunnukset (mainostunnus) | Device or other IDs | Mainonta tai markkinointi · Analytiikka · Petosten esto, tietoturva |
| Likimääräinen sijainti (IP-osoitteesta) | Location → Approximate location | Mainonta tai markkinointi · Analytiikka · Petosten esto |
| Sovelluksen vuorovaikutus (mainosten katselut ja napautukset) | App activity → App interactions | Mainonta tai markkinointi · Analytiikka |
| Diagnostiikka | App info and performance → Diagnostics | Analytiikka · Petosten esto |

Pelin omat tallennukset pysyvät puhelimessa, joten niitä ei ilmoiteta.

### Muut ilmoitukset
- Uutissovellus (News app): **Ei**
- Valtiollinen sovellus (Government app): **Ei**
- Rahoitusominaisuudet (Financial features): **Ei mitään**
- Terveys (Health): **Ei mitään**
- Mainostunnus (Advertising ID): **Kyllä, sovellus käyttää mainostunnusta**: tarkoitus **Mainonta tai markkinointi** ja **Analytiikka**. (AdMob lisää tarvittavan `AD_ID`-luvan automaattisesti.)
- Etualapalvelut (Foreground service permissions): peli ei käytä niitä itse. Jos Play Console kysyy, `FOREGROUND_SERVICE`-lupa tulee Googlen mainos-SDK:n mukana (WorkManager) eikä sille ole tyyppiä, joten valitse **None / ei mitään**.

---

## App Store Connect → App Privacy (iPhone)

*Myöhemmin, kun iPhone-versio tehdään. Unity-versiossa iOS käyttää vielä testimainoksia, ja seurantakysely (ATT) ja tietosuojaluettelo lisätään iOS-käännöksen yhteydessä.*

**Do you or your third-party partners collect data from this app? → Yes**

| Data type | Linked to the user? | Used for tracking? | Purposes |
|---|---|---|---|
| Identifiers → Device ID | No | **Yes** (only if the player allows tracking) | Third-Party Advertising, Analytics |
| Usage Data → Product Interaction | No | No | Third-Party Advertising, Analytics |
| Usage Data → Advertising Data | No | No | Third-Party Advertising, Analytics |
| Location → Coarse Location | No | No | Third-Party Advertising, Analytics |
| Diagnostics → Crash Data, Performance Data | No | No | Analytics |

- Age rating questionnaire: Alcohol, Tobacco, or Drug Use or References → **Infrequent/Mild** (beer and cider are sold in the shop), everything else **None**. No gambling, no unrestricted web access, no user-generated content.
- The game already shows the iOS tracking question (App Tracking Transparency) and includes the required privacy manifest (`ios/App/App/PrivacyInfo.xcprivacy`).
