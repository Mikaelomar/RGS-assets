# Hahmojen rakentaminen (Rocketbox)

Pelin ihmiset ovat Microsoftin **Rocketbox Avatar Library** -hahmoja (MIT-lisenssi,
https://github.com/microsoft/Microsoft-Rocketbox). Nämä työkalut tekevät kansion `Assets/Resources/Characters`:

- hahmojen FBX-mallit (`<id>/<id>.fbx`)
- tekstuurit puhelimille muunnettuina: `<osa>_c` väri, `<osa>_n` normaalikartta, `<osa>_s` kiilto
  (hiukset, ripset ja lasit ovat PNG-kuvia, joissa on läpinäkyvyys)
- `characters.json`: hahmolista (sukupuoli, roolit, pituus, materiaalit)
- `anims.bytes`: 30 animaatiota liikekaappauksesta (kävely, hidas kävely, seisominen, katselu, odotus, puhelin,
  tuotteen ottaminen, työ, työ pöydän ääressä, kyykky, vilkutus, puhuminen, kuuntelu ja kassin kantaminen),
  naisille ja miehille omat

## Tarvitaan

- git, Python 3, Pillow ja numpy (`pip install pillow numpy`)
- Node.js ja Playwright: `npm install -g playwright` ja `npx playwright install chromium`
- `npm install` kansiossa `supermarket-simulator` (three.js lukee FBX-tiedostot)

## Ajaminen

```
git clone --filter=blob:none --no-checkout https://github.com/microsoft/Microsoft-Rocketbox.git rocketbox
python3 fetch_rocketbox.py rocketbox work
python3 build_characters.py rocketbox work
```

`fetch_rocketbox.py` hakee vain pelin käyttämät tiedostot (noin 60 FBX-tiedostoa). Älä aja kloonissa
`git checkout`- tai `git ls-tree -l` -komentoja: ne lataavat koko kirjaston, joka on kymmeniä gigatavuja.

## Muuttaminen

- **Hahmo lisää:** lisää rivi tiedostoon `avatars.json` (`id`, kansio `folder` kuten `Adults` tai `Professions`,
  roolit `roles`, piilotettavat osat `hide`, esimerkiksi `["hat"]`). Roolit: `customer` (asiakkaat ja jalankulkijat),
  `staff` (kassat), `security`, `bakery`, `delivery`.
- **Animaatio lisää:** lisää tiedostoon `animspec.json` kaksi riviä, `f_<nimi>` ja `m_<nimi>`. `loop` = toistuu,
  `locomotion` = kävely (nopeus mitataan ja liike poistetaan juuriluusta), `maxDur` = pitkä silmukka lyhennetään
  (pelissä silmukan sauma häivytetään). Animaatiot ovat Rocketboxin kansiossa `Assets/Animations`.

## Tiedostomuoto

`anims.bytes` (RBAN 1, little endian): luiden nimet, naisen ja miehen perusasento, sitten jokainen animaatio:
nimi, liput (1 silmukka, 2 lyhennetty), fps, kuvien määrä, kävelynopeus (m/s), kesto, luut joiden kierto ei muutu
(tallennetaan kerran), ja joka kuvasta juuriluun sijainti (cm) sekä muuttuvien luiden kierrot (16-bittiset
kvaterniot). `web/animplay.js` on lukijan malli; pelissä sama on `Assets/Scripts/Characters/RbAnimPack.cs`.
