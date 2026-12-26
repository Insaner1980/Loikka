# Loikka - Käyttöohje

Tervetuloa Loikkaan! Tämä sovellus auttaa sinua seuraamaan lastesi yleisurheilutuloksia, ennätyksiä ja kehitystä.

---

## Sisällysluettelo

1. [Aloitus](#aloitus)
2. [Lähtöviiva (etusivu)](#lähtöviiva-etusivu)
3. [Urheilijat](#urheilijat)
4. [Tulokset](#tulokset)
5. [Kilpailut](#kilpailut)
6. [Kalenteri](#kalenteri)
7. [Tilastot](#tilastot)
8. [Tavoitteet](#tavoitteet)
9. [Kuvat](#kuvat)
10. [Asetukset ja varmuuskopiointi](#asetukset-ja-varmuuskopiointi)
11. [Pikanäppäimet](#pikanäppäimet)
12. [Sanasto](#sanasto)
13. [Ongelmatilanteet](#ongelmatilanteet)

---

## Aloitus

### Ensimmäinen urheilija

1. Avaa **Urheilijat**-sivu (sivupalkista tai paina `2`)
2. Klikkaa **"Lisää urheilija"** -nappia (tai paina `Ctrl+U`)
3. Täytä tiedot:
   - **Etunimi** ja **Sukunimi**
   - **Syntymävuosi** (tästä lasketaan ikäluokka automaattisesti)
   - **Seura** (valinnainen)
4. Klikkaa **Tallenna**

### Ensimmäinen tulos

1. Avaa **Tulokset**-sivu (sivupalkista tai paina `3`)
2. Klikkaa **"Lisää tulos"** (tai `Ctrl+U`)
3. Valitse:
   - **Urheilija** (pudotusvalikosta)
   - **Laji** (esim. 60m, pituushyppy, kuulantyöntö)
   - **Tulos** (aika tai matka)
   - **Päivämäärä**
   - **Kilpailu vai harjoitus**
4. Klikkaa **Tallenna**

---

## Lähtöviiva (etusivu)

Voit lisätä ensimmäisen urheilijan suoraan Lähtöviivalta. Kun urheilijoita on jo lisätty, samasta paikasta voi kirjata tuloksen.

Ylärivillä näkyvät urheilijoiden, tulosten ja omien ennätysten määrät. Alla näet kaksi seuraavaa kilpailua, kolme uusinta tulosta tulospäivän mukaan, kolme urheilijaa ja kaksi pisimmälle edennyttä aktiivista tavoitetta. **Näytä kaikki** avaa kyseisen osion oman sivun.

## Urheilijat

Luettelossa näkyvät profiilikuva tai nimikirjaimet, nimi, ikäsarja, seura, tulosmäärä ja viimeisimmän kilpailun päivämäärä.

### Urheilijan lisääminen

1. Klikkaa **"Lisää urheilija"**
2. Täytä etunimi, sukunimi ja syntymävuosi
3. Seura (valinnainen)
4. Klikkaa **Tallenna**

### Urheilijan muokkaaminen

Avaa urheilijan profiili ja klikkaa **"Muokkaa"** ylhäällä.

### Urheilijan poistaminen

Avaa urheilijan profiili ja klikkaa roskakori-ikonia ylhäällä.

### Urheilijan profiilisivu

Valitse urheilijan nimi. Profiilin yläosassa näkyvät perustiedot, mitalit ja tulosmäärät.

- **Ennätykset** näyttää omat ennätykset. Kun valitset kauden, näet myös kyseisen kauden parhaan tuloksen, sen päivän ja taitomerkin.
- **Tulokset** näyttää tuloshistorian.
- **Mitalit** näyttää mitalit kilpailuittain.
- **Kehitys** näyttää valitun lajin kehityksen.
- **Tavoitteet** näyttää urheilijan tavoitteet.

### Ikäluokat

Sovellus laskee ikäluokan automaattisesti syntymävuoden perusteella:

| Merkintä | Selitys |
|----------|---------|
| T3–T15, P3–P15 | Jokaiselle ikävuodelle oma sarja. Tulosten suodatin käyttää tulosvuotta. |
| N17/M17, N19/M19, N22/M22 | 16–17-, 18–19- ja 20–22-vuotiaat |
| N, M | Yleinen sarja |

---

## Tulokset

### Tuloslistaus

Tulokset ovat päivämäärän mukaisessa järjestyksessä uusimmasta alkaen. Voit rajata luetteloa urheilijan, lajin, kauden, tyypin tai ikäsarjan mukaan. Valitse useita rivejä Ctrl-näppäin painettuna, niin valintaa koskevat toiminnot tulevat näkyviin.

### Tuloksen lisääminen

1. Klikkaa **"Lisää tulos"**
2. Täytä:
   - **Urheilija**
   - **Laji**
   - **Tulos** (katso muoto alla)
   - **Päivämäärä**
   - **Tyyppi** (kilpailu/harjoitus)
   - **Kilpailun taso** (Seurakisat, PM, SM jne.) - valinnainen

### Tulosmuodot

| Lajityyppi | Esimerkki | Miten kirjoitetaan |
|------------|-----------|-------------------|
| Pikajuoksut (alle 200m) | 8.54 s | `8.54` (sekunnit ja sadasosat) |
| Pikajuoksut (200m+) | 25.34 s | `0:25.34` (minuutit, sekunnit, sadasosat) |
| Keskimatkat | 2:34.56 | `2:34.56` |
| Kestävyys | 11:23.45 | `11:23.45` |
| Maastojuoksu | 4:32.10 | `4:32.10` |
| Viestit | 52.34 s | `0:52.34` (minuutit, sekunnit, sadasosat) |
| Kävely | 3:45.20 | `3:45.20` |
| Hypyt | 425 cm | `425` (senttimetrit) |
| Heitot | 28.50 m | `28.50` (metrit ja senttimetrit) |
| Cooper | 2025 m | `2025` (kokonaiset metrit) |
| Moniottelu | 2500 p | `2500` (pisteet, lasketaan osalajeista) |

### Lisätiedot lajeittain

Joillakin lajeilla on lisäkenttiä:

**Tuuli** (pikajuoksut, pituus, kolmiloikka, aitajuoksut)
- Kirjoita tuulilukema, esim. `+1.8` tai `-0.5`
- Yli +2,0 m/s myötätuuli estää ennätyksen 14-vuotiailla ja vanhemmilla, vuodesta 2027 myös lapsilla. Vuodesta 2027 12–13-vuotiaiden tuulimittauslajeissa tarvitaan ulkoradalla tuulilukema. Valitse hallikilpailun tasoksi Hallikisat.

**Välineen paino** (heitot)
- Kirjoita keihään paino grammoina ja muut välinepainot kiloina.
- Eri painoille lasketaan omat ennätykset

**Aitakorkeus** (aitajuoksut)
- Kirjoita korkeus senttimetreinä (esim. 76,2) ja aitaväli metreinä.

### Tuloksen status

Joskus suoritus ei onnistu. Valitse status:

| Status | Milloin käytetään |
|--------|-------------------|
| Hyväksytty | Normaali hyväksytty tulos |
| NM | Ei tulosta (esim. kaikki hypyt epäonnistuneet) |
| DNS | Ei startannut (esim. sairastui) |
| DNF | Keskeytti kesken suorituksen |
| DQ | Hylätty sääntörikkomuksesta |

### Ennätykset

Sovellus pitää kirjaa ennätyksistä:

- **OE (Oma ennätys)** = Paras tulos koskaan kyseisessä lajissa
- **KE (Kauden ennätys)** = Paras kilpailutulos kyseisenä kalenterivuonna
- **SE (Suomen ennätys)** = Suomen ennätys

Harjoitukset näkyvät omana ryhmänään. Niistä ei tule kilpailuennätyksiä eikä taitomerkkejä.

---

## Kilpailut

### Kilpailukalenteri

Kilpailut-sivulla näet tulevat ja menneet kilpailut. Kilpailukortissa näkyy:
- Kilpailun nimi
- Päivämäärä ja paikka
- Osallistuvat urheilijat
- Kilpailun taso (Seurakisat, PM, SM jne.)

### Kilpailun lisääminen

1. Klikkaa **"Lisää kilpailu"**
2. Täytä:
   - **Kilpailun nimi** (esim. "Piirinmestaruudet")
   - **Päivämäärä**
   - **Paikka** (valinnainen)
   - **Taso** (Seurakisat, Koululaiskisat, PM, SM jne.)
   - **Lajit** - Valitse mitkä lajit kilpailussa on
   - **Osallistujat** - Valitse ketkä urheilijat osallistuvat
3. Tallenna

### Kilpailun taso

- Seurakisat
- Koululaiskisat
- Seuran sisäiset kisat
- Seuraottelut
- Piirikisat
- Piirinmestaruuskilpailut (PM)
- Hallikisat
- Aluekisat
- Pohjola Seuracup
- SM-kilpailut

---

## Kalenteri

Valitse päivä nähdäksesi sen kilpailut kuukausikalenterin vieressä. **Näytä tulevat kilpailut** palauttaa luettelon lähestyvistä kilpailuista.

## Tilastot

Valitse urheilija, laji ja kausi. Harjoitukset, kilpailut ja eri välineillä tehdyt tulokset näkyvät omissa kaavioissaan. Näet arvot myös luettelossa. Voit näyttää tavoitteen ja taitomerkkirajat, jos ne ovat käytettävissä valitussa sarjassa.

## Tavoitteet

Tavoitteet-sivulla voit asettaa ja seurata tavoitteita.

### Tavoitteen lisääminen

1. Klikkaa **"Lisää tavoite"**
2. Täytä:
   - **Urheilija**
   - **Laji**
   - **Tavoitetulos** (esim. 60m alle 9.00)
   - **Tavoitepäivä** (valinnainen)
3. Tallenna

### Tavoitteen seuranta

Tavoitekortti näyttää:
- Nykyisen parhaan tuloksen
- Tavoitetuloksen
- Edistymisen prosentteina
- Jäljellä olevan matkan tavoitteeseen

**Tilat:**
- **Kesken** - Tavoitetta ei ole vielä saavutettu
- **Lähellä!** - Alle 10% puuttuu
- **Saavutettu** - Tavoite saavutettu

---

## Kuvat

Kuvat-sivulla on kuvagalleria.

### Kuvien lisääminen

Valitse **Kuvat** ja **Lisää kuva**. Valitse tiedosto tietokoneelta ja liitä kuva urheilijaan tai kilpailuun. Voit antaa tapahtumalle nimen. Rajaa galleria urheilijan, kilpailun tai vuoden mukaan.

### Kuvien katselu

- Klikkaa kuvaa avataksesi sen isompana
- Selaa kuvia nuolinäppäimillä
- Sulje painamalla `Esc`, klikkaamalla × tai kuvan ulkopuolelle

---

## Asetukset ja varmuuskopiointi

Asetuksissa voit valita teeman, avata käyttöohjeen, tuoda ja viedä tietoja sekä hallita Google Drive -varmuuskopioita.

### Vaalea tai tumma teema

Avaa asetuksista **Ulkoasu** ja valitse teemaksi **Laitteen mukaan**, **Vaalea** tai **Tumma**. Valinta koskee vain tätä tietokonetta.

### Varmuuskopioi tietokanta ja kuvat

Avaa **Asetukset** ja **Varmuuskopiointi**. Yhdistä Google Driveen ja valitse **Varmuuskopioi Driveen**. Valitse **Tietokanta**, **Profiilikuvat** ja **Gallerian kuvat**. Jätä **Valitse yksittäiset kuvat** pois päältä, jotta kaikki Loikan kuvakansioiden kuvat tulevat mukaan. Tarkista lopuksi, että siirto onnistui.

Voit palauttaa kopion asetusten kohdasta **Tietojen palauttaminen**. Tietokannan palautus korvaa käytössä olevat tiedot. Valitse palautukseen myös molemmat kuvaryhmät.

### Vie tietoja JSON-tiedostoon

1. Avaa **Asetukset**
2. Avaa **Tietojen tuonti ja vienti** ja valitse **Vie tiedot JSON-tiedostoon**
3. Valitse tallennuspaikka (esim. Työpöytä)
4. Anna tiedostolle nimi
5. Klikkaa **Tallenna**

Tiedosto sisältää urheilijat, tulokset, kilpailut, tavoitteet ja mitalit. **Kuvatiedostot, kilpailujen osallistujaluettelot ja asetukset jäävät pois.** Pelkästä JSON-tiedostosta ei voi palauttaa kadonneita kuvia.

### Tuo tietoja JSON-tiedostosta

1. Avaa **Asetukset**
2. Avaa **Tietojen tuonti ja vienti** ja valitse **Tuo JSON-tiedosto**
3. Valitse aiemmin tallennettu `.json`-tiedosto
4. Klikkaa **Avaa**

Tarkista yhteenveto ja vahvista tuonti. Loikka lisää uudet tietueet ja päivittää samalla tunnisteella löytyvät tiedot. Tiedostosta puuttuvat tietueet säilyvät. Loikka tekee tietokannasta palautuskopion ennen tuontia.

### Missä tiedot sijaitsevat?

Näin avaat asennetun Windows-sovelluksen oletuskansion, jos et ole valinnut erillistä tietohakemistoa.

1. Paina `Windows + R`
2. Kirjoita `%LOCALAPPDATA%\Loikka.Native.Beta`
3. Paina Enter

Kansiossa on:
- `loikka.db` - Tietokanta
- `photos/` - Kuvat
- `profile_photos/` - Profiilikuvat

---

## Pikanäppäimet

### Yleiset

| Näppäin | Toiminto |
|---------|----------|
| `Ctrl + U` | Lisää uusi (urheilija, tulos, kilpailu - riippuu sivusta) |
| `Esc` | Sulje dialogi / Poistu valintatilasta / Sulje kuva |
| Klikkaa tyhjää | Poistu valintatilasta |

### Navigointi

| Näppäin | Sivu |
|---------|------|
| `1` | Lähtöviiva |
| `2` | Urheilijat |
| `3` | Tulokset |
| `4` | Kalenteri |
| `5` | Tilastot |
| `6` | Tavoitteet |
| `7` | Kuvat |
| `8` | Asetukset |

### Kalenteri

| Näppäin | Toiminto |
|---------|----------|
| `←` | Edellinen kuukausi |
| `→` | Seuraava kuukausi |
| `T` | Mene tähän päivään |

### Kuvien katselu

| Näppäin | Toiminto |
|---------|----------|
| `←` | Edellinen kuva |
| `→` | Seuraava kuva |
| `Esc` | Sulje |

---

## Sanasto

| Lyhenne | Merkitys |
|---------|----------|
| **OE** | Oma ennätys (Personal Best) - paras tulos koskaan |
| **KE** | Kauden ennätys (Season Best) - paras tulos tänä vuonna |
| **SE** | Suomen ennätys (National Record) |
| **DNS** | Did Not Start - ei startannut |
| **DNF** | Did Not Finish - keskeytti |
| **DQ** | Disqualified - hylätty |
| **NM** | No Mark - ei hyväksyttyä tulosta |
| **w** | Wind-assisted - tuuliavusteinen (tuuli > +2.0 m/s) |

### Lajikategoriat

| Kategoria | Lajit |
|-----------|-------|
| Pikajuoksut | 40m, 60m, 100m, 150m, 200m, 300m, 400m |
| Keskimatkat | 600m, 800m, 1000m, 1500m, 2000m |
| Kestävyys | 3000m, 5000m, 10000m |
| Aitajuoksut | 60m aj, 80m aj, 100m aj, 200m aj, 300m aj, 400m aj |
| Hypyt | Pituus, kolmiloikka, korkeus, seiväs |
| Heitot | Kuula, kiekko, keihäs, moukari, pallo |
| Moniottelu | 3-ottelu, 4-ottelu, 5-ottelu, 7-ottelu |
| Kävely | 600m, 800m, 1000m, 2000m, 3000m, 5000m, 10km kävely |
| Maastojuoksu | 500m, 1km, 2km, 4km, 10km maasto |
| Viestit | 8x40m sukkulaviesti, 4x50m, 4x100m, 4x200m, 4x300m, 4x400m, 4x800m viesti |
| Muut | Cooper-testi (12 min juoksu, tulos metreissä) |

---

## Ongelmatilanteet

### Sovellus ei käynnisty

1. Kokeile käynnistää tietokone uudelleen
2. Tarkista että sovellus on asennettu oikein

### Tiedot eivät tallennu

- Varmista että levytilaa on riittävästi
- Kokeile käynnistää sovellus uudelleen

### Kuvat eivät näy

- Tarkista, että kuvatiedostot ovat paikoillaan. Oletuskansion `%LOCALAPPDATA%\Loikka.Native.Beta` alla galleriakuvat ovat kansiossa `photos` ja profiilikuvat kansiossa `profile_photos`.
- Kokeile käynnistää sovellus uudelleen

### Unohdin varmuuskopioida

Jos tietokone hajoaa etkä ole varmuuskopioinut, tiedot ovat valitettavasti menetetty. Muista varmuuskopioida säännöllisesti!

**Suositus:** Varmuuskopioi vähintään kerran kuukaudessa tai aina isojen kilpailujen jälkeen.

---

*Tämä ohje päivitetty: 30.12.2025*

*Loikka - Seuraa kehitystä, juhli ennätyksiä!*
