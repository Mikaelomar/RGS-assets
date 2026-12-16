# Supermarket Life – Unity-versio

Tämä on Supermarket Life -pelin Unity-versio. Kaikki pelin tiedot tulevat nykyisestä selainversiosta (`supermarket-simulator/`):
tuotteet, kalusteet, kaupan pohjapiirros, tasot ja hinnat. Kauppa, kaupunki, kalusteet ja tuotteet näyttävät siksi samoilta.

## Avaaminen

1. Asenna **Unity 6** (6000.0 LTS tai uudempi) Unity Hubista. Lisää asennukseen moduulit **Android Build Support** ja **iOS Build Support**.
2. Valitse Unity Hubissa **Add → Add project from disk** ja valitse tämä `supermarket-unity`-kansio.
   Jos Hub sanoo, että editoriversio puuttuu, valitse oma Unity 6 -versiosi.
3. Ensimmäinen avaus kestää muutaman minuutin, koska Unity tuo mallit, hahmot ja tekstuurit.
   Asetukset tehdään automaattisesti: Android- ja iOS-asetukset, Linear-värit ja kohtaus `Assets/Scenes/Main.unity`.
   Jos Unity pyytää käynnistämään itsensä uudelleen (Input Handling), valitse **Yes**.
4. Paina **Play**.

Asetukset voi ajaa uudelleen valikosta **Supermarket → Setup Project**.

## Ohjaus

| | Tietokone | Puhelin |
|---|---|---|
| Kävely | W A S D tai nuolinäppäimet | vedä näytön vasemmalla puolella |
| Juoksu | Shift | RUN-nappi |
| Katselu | klikkaa peliä ja liikuta hiirtä (Esc vapauttaa hiiren) | vedä näytön oikealla puolella |
| Kauppa auki / kiinni | klikkaa CLOSED / OPEN -nappia | napauta CLOSED / OPEN -nappia |
| Kello 3 tuntia eteenpäin (testi) | ☰-nappi oikealla ylhäällä | ☰-nappi |

## Mitä on valmiina (vaihe 1: kävely kaupassa)

- Kauppa: lattiat, katot, seinät, lasinen julkisivu, automaattiovet, takahuoneet ja kyltti
- Kaupunki: katu, jalkakäytävät, naapuritalot, puut, katuvalot, mainostaulu ja liikenne
- Taivas, aurinko, yö ja päivä, ikkunoiden ja katuvalojen valot yöllä
- Kalusteet aloituspelistä ja hyllyt täynnä tuotteita
- Pelaajan liikkuminen törmäyksineen, kosketusohjaimet ja yläpalkki (raha, taso, päivä, kello)

## Oikeat ihmiset

- 25 aidon näköistä hahmoa (Microsoft Rocketbox): 20 asiakasta, 2 kassaa, vartija, leipuri ja lähetti
- 30 liikekaappausanimaatiota: kävely, hidas kävely, seisominen, katselu, odotus, puhelin, tuotteen ottaminen,
  kassatyö, puhuminen, kuuntelu ja kassin kantaminen (naisille ja miehille omat)
- Jalankulkijat kulkevat kummallakin jalkakäytävällä, ja osa pysähtyy katsomaan näyteikkunoita tai puhelinta
- Kun kauppa on auki (OPEN-nappi), asiakkaat tulevat sisään, ottavat korin telineestä, katselevat hyllyjä ja
  ottavat tuotteita, jonottavat kassalle, nostavat korin tiskille, maksavat ja lähtevät ostoskassin kanssa
- Kassa palvelee asiakasta tiskin takana, ja lähellä olevat ihmiset vilkaisevat pelaajaa
- Kävely etsii reitin hyllyjen ja seinien ohi, ihmiset väistävät toisiaan ja pelaajaa, ja automaattiovet aukeavat heille

## Seuraavaksi

- Vaihe 2: tilaaminen, laatikot, hyllyttäminen, asiakkaiden ostoslistat ja tunnelma, kassalla skannaus ja maksut,
  tallennus ja AdMob-mainokset (asiakkaat käyttävät jo valmiita hahmoja ja animaatioita)
- Vaihe 3: kaikki selainversion toiminnot (työntekijät, laajennukset, tehtävät, joulu…)

## Rakenne

- `Assets/Scripts/Core` – JSON-lukija, pelidata, koordinaattimuunnokset (selain ↔ Unity), materiaalit ja mallien lataus
- `Assets/Scripts/World` – kauppa (`Store`), kaupunki (`City`), päivä ja yö (`DayNight`)
- `Assets/Scripts/Game` – pelin tila, kalusteet, hyllyjen tuotteet, pelaaja, ohjaus, käynnistys (`GameRoot`),
  reitinhaku (`NavGrid`), kävelijä (`Agent`) ja ihmiset (`PeopleDemo`)
- `Assets/Scripts/Characters` – hahmot (`CharacterLibrary`), animaatiot (`HumanAnimator`, `RbAnimPack`)
- `Assets/Scripts/UI` – yläpalkki ja kosketusohjaimet
- `Assets/Editor` – projektin asetukset sekä mallien ja tekstuurien tuontiasetukset
- `Assets/Resources/WebExport` – selainversiosta viety data, mallit ja tekstuurit
- `Assets/Resources/Characters` – hahmot, niiden tekstuurit, `characters.json` ja animaatiot (`anims.bytes`)
- `Assets/Resources/Shaders`, `Assets/Resources/Fonts` – varjostimet ja fontit
- `Tools/Characters` – työkalut, joilla hahmot ja animaatiot tehdään Rocketbox-kirjastosta

Selainversion koordinaatit säilyvät koodissa sellaisinaan: Unity-sijainti on (x, y, −z) ja kääntökulma −ry.

## Datan päivittäminen

Jos selainversion tuotteet, kalusteet tai mallit muuttuvat, aja `supermarket-simulator`-kansiossa:

```
npx vite --config tools/trailer/vite.trailer.config.mjs &
node tools/export-unity.mjs
```

Hahmojen ja animaatioiden lisääminen: katso `Tools/Characters/README.md`.

## Lisenssit

Fontit Lilita One ja Nunito ovat SIL Open Font License 1.1 -lisenssin alaisia (`Assets/Resources/Fonts/*-OFL.txt`).

Hahmot ja animaatiot ovat Microsoft Rocketbox Avatar Library -kirjastosta, MIT-lisenssi, Copyright (c) 2020 Microsoft
(`Assets/Resources/Characters/ROCKETBOX-LICENSE.txt`).
