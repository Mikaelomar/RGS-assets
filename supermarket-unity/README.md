# Supermarket Life – Unity-versio

Tämä on Supermarket Life -pelin Unity-versio. Kaikki pelin tiedot tulevat nykyisestä selainversiosta (`supermarket-simulator/`):
tuotteet, kalusteet, kaupan pohjapiirros, tasot ja hinnat. Kauppa, kaupunki, kalusteet ja tuotteet näyttävät siksi samoilta.

## Avaaminen

1. Asenna **Unity 6** (6000.0 LTS tai uudempi) Unity Hubista. Lisää asennukseen moduulit **Android Build Support** ja **iOS Build Support**.
2. Valitse Unity Hubissa **Add → Add project from disk** ja valitse tämä `supermarket-unity`-kansio.
   Jos Hub sanoo, että editoriversio puuttuu, valitse oma Unity 6 -versiosi.
3. Ensimmäinen avaus kestää muutaman minuutin, koska Unity tuo mallit ja tekstuurit.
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

## Seuraavaksi

- Vaihe 2: tilaaminen, laatikot, hyllyttäminen, asiakkaat, kassa, maksut, tallennus ja AdMob-mainokset
- Vaihe 3: kaikki selainversion toiminnot (työntekijät, laajennukset, tehtävät, joulu…)
- Oikean näköiset ihmiset (Humanoid-hahmot ja animaatiot)

## Rakenne

- `Assets/Scripts/Core` – JSON-lukija, pelidata, koordinaattimuunnokset (selain ↔ Unity), materiaalit ja mallien lataus
- `Assets/Scripts/World` – kauppa (`Store`), kaupunki (`City`), päivä ja yö (`DayNight`)
- `Assets/Scripts/Game` – pelin tila, kalusteet, hyllyjen tuotteet, pelaaja, ohjaus ja käynnistys (`GameRoot`)
- `Assets/Scripts/UI` – yläpalkki ja kosketusohjaimet
- `Assets/Editor` – projektin asetukset ja tekstuurien tuontiasetukset
- `Assets/Resources/WebExport` – selainversiosta viety data, mallit ja tekstuurit
- `Assets/Resources/Shaders`, `Assets/Resources/Fonts` – varjostimet ja fontit

Selainversion koordinaatit säilyvät koodissa sellaisinaan: Unity-sijainti on (x, y, −z) ja kääntökulma −ry.

## Datan päivittäminen

Jos selainversion tuotteet, kalusteet tai mallit muuttuvat, aja `supermarket-simulator`-kansiossa:

```
npx vite --config tools/trailer/vite.trailer.config.mjs &
node tools/export-unity.mjs
```

## Lisenssit

Fontit Lilita One ja Nunito ovat SIL Open Font License 1.1 -lisenssin alaisia (`Assets/Resources/Fonts/*-OFL.txt`).
