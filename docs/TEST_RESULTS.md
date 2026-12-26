# Loikka: testitulokset ja säilytettävät versiot

Yhteenveto on koottu 30.10.2026 ja päivitetty 26.12.2026. Eri päivien tulokset koskevat eri koonteja.

## Viimeisimmät tulokset testialueittain

| Alue | Ajankohta ja tulos | Rajaus |
| --- | --- | --- |
| Loikka.Tests | 26.12.2026, 426/426 | PR 1:n korjaukset. Synkronointi tarkistettiin erillisillä SQLite-tietokannoilla ja paikallisella testipalvelulla. |
| Release/x64-koonti | 26.12.2026, 0 varoitusta ja 0 virhettä | Paikallinen työpuu. Asennuspakettia ei rakennettu. |
| Kuvakoodekit | 26.12.2026, 5/5 | Kuvien käsittely ilman käyttöliittymän avaamista. |
| Node-migraatiogeneraattori | 26.12.2026, 2/2 | Synteettinen vertailuaineisto ja tyhjä aineisto. |
| Käyttöliittymä | 25.12.2026, julkaistun koonnin 87/87 ja myöhemmän Sonar-ajon 82/82 | Eri ajot ennen PR 1:n korjauksia. Jälkimmäinen kattoi perustoiminnot, paikalliset työkalut, kuvat ja regressiot. |
| SonarQube | 25.12.2026, Quality Gate hyväksytty, 0 avointa tai vahvistettua havaintoa | Uuden koodin kattavuus 86,4 % ennen PR 1:n korjauksia. |

## Lokakuun 2026 arkistoidut tulokset

Seuraava taulukko kuvaa lokakuun koonteja. Myöhempien ajojen yksityiskohdat ovat päivätyissä luvuissa.

| Alue | Ajankohta ja tulos | Rajaus |
| --- | --- | --- |
| Loikka.Tests | 29.10., 370/370, ei epäonnistuneita tai ohitettuja | Lokakuun jatkokorjausajon TRX-laskurit tarkistettiin koontia tehtäessä. |
| Release/x64-koonti | 29.10.: hyväksytty, 0 varoitusta ja virhettä | Jatkokorjausraportin koonti; ei tässä siivouksessa tehty uusi koonti. |
| Kuvakoodekit | 28.10.: 5/5 | PNG, JPEG, WebP, GIF ja vioittunut kuva; ei kaikkien mahdollisten kuvatiedostojen takuu. |
| Node-migraatiogeneraattori | 28.10.: 2/2 | Synteettinen vertailuaineisto ja tyhjä aineisto. |
| Paikalliset työkalut | 29.10.: 27/27 | JSON-vienti ja tuonti, peruutus, muuttuva tiedosto, ID-päivitykset, rollback ja uudelleenkäynnistys. |
| Tuonnin esikatselu | 29.10.: 3/3 | Virheellinen kuvapolku, urheilija ja lajiviite hylätään ennen vahvistusta/kirjoitusta. |
| Asetusten palautuminen | 29.10.: 1/1 | Palautuskopion tarkka polku ilmoituksessa, alkuperäisten tavujen säilyminen ja uudelleenkäynnistys. |
| Sulkeminen tallennuksen aikana | 29.10.: 1/1 tavallisella koonnilla | SQLite-kirjoituksen odotus, toistuva sulkeminen ja instanssilukon elinkaari. |
| Sulkemisen poikkeuspolku | 29.10.: 1/1 erillisellä vikainjektiokoontilla | Myöhempi sulkeminen onnistuu virheilmoituksen jälkeen. Vikainjektio ei kuulu tuotantokoodiin. |
| Laajempi natiivi UI | 28.10.: oletus 28/28, kuvat 11/11, regressiot 13/13, ikkuna/näppäimistö 4/4 | Eri tarkasti tunnistettuja yöajon koonteja. Ikkuna-ajo 144 DPI:llä ja tekstikertoimella 1. Täydentävät korjaustapaukset ja rajat ovat arkiston yöraportissa. |
| Windowsin näyttö- ja tekstiskaalaus | 15.10. R3: kaikki kuusi yhdistelmää läpäisivät rajatun matriisin | Näyttö 100/150/200 % × teksti 100/200 %. Ei uusittu 28.–29.10. koonneista. |
| R3:n paikallinen hyväksyntä | 15.10.: 80/80 osatapausta | 28 oletus-, 27 paikallis-, 11 kuva-, 4 ikkuna- ja 10 regressiotapausta. Ei koko 55 laajan julkaisukriteerin hyväksyntä. |
| R2-asennuspaketti | 15.10.: asennus, päivitys ja poisto läpäisivät paikalliset tarkistukset | Synteettisen datan ja ylimääräisten säilytettävien tiedostojen säilyminen tarkistettiin. Paketti ei sisällä myöhempiä R3- tai 28.–29.10. korjauksia. |
| SonarQube | 16.10.: paikalliseen talteenottoon kirjattu Quality Gate OK, uusi kattavuus 82,3 % | Palvelutehtävä SUCCESS. Historiallinen tallenne, ei uusi verkkotarkistus eikä arvio myöhemmistä muutoksista. |

## Mustavalkoinen ulkoasu, 22.12.2026

Release/x64-koonti: 0 varoitusta ja 0 virhettä. Loikka.Tests 380/380, kuvakoodekit 5/5. Kuitit ovat hakemistossa `.native-artifacts/monochrome-20261222`.

| UI-ajo | Tulos |
| --- | --- |
| Oletus, kuvat, paikalliset työkalut | 29/29, 11/11 ja 27/27 |
| Regressiot | 14/14 toisella ajolla. Ensimmäisellä kuvankatselun Tab-tarkistus katkesi UI Automation -virheeseen. |
| Ikkuna ja näppäimistö | Hyväksytty toisella ajolla. Ensimmäinen luki ikkunan kooksi 0 × 0; sama virhe tuli myös muutosta edeltävällä versiolla. |
| Kuormitus | Hyväksytty yhdessä kolmesta näkyvästä ajosta. Kaksi katkesi, kun testi luetteli Windowsin tallennusikkunan sisältöä. Nopeutta ei verrattu aiempaan. |

Tumma ja vaalea teema tarkistettiin kuvakaappauksista synteettisillä tiedoilla, samoin teeman vaihto Lähtöviiva-näkymän ollessa auki. Suurikontrastista tilaa ei tarkistettu.

Asennuspaketti: `.native-artifacts/loikka-release/installer/Loikka-1.0.0-x64-setup.exe`, SHA-256 `2F5983FDC9510BF50730C245F7F69968E8F5A9F62C30A01FAA8017C4F689B818`. Näkyvä nimi on Loikka ja paketti sisältää teemavalinnan. Päivitysasennus onnistui 22.12.2026: kaikki 530 asennettua tiedostoa vastasivat julkaisua. Nimen vaihtuminen sovellusluettelossa ja vanhan nimen pikakuvakkeiden poistuminen tarkistettiin. Poistoa ja puhtaan koneen asennusta ei testattu. Edellinen ulkoasu on paketissa `.native-artifacts/sync-release/installer`.

### Teemavalinta

Release/x64-koonti: 0 varoitusta ja 0 virhettä, Loikka.Tests 385/385. Vaalea, Tumma ja Laitteen mukaan tarkistettiin kuvakaappauksista piilotetulla työpöydällä synteettisillä tiedoilla, samoin valinnan tallentuminen, uudelleenkäynnistys vaaleana ja ikkunan painikkeiden värit. Suurikontrastista tilaa ei tarkistettu.

UI-testit ajettiin piilotetulla työpöydällä testiskriptien kopiolla, josta kohdistuksen asettaminen oli poistettu. Siellä ikkunan etualaa ja näppäimistöä vaativat kohdat eivät toimi, joten sarjat eivät menneet kokonaan läpi:

| UI-ajo | Teemavalinnan versio | Edellinen versio |
| --- | --- | --- |
| Paikalliset työkalut | 24 tarkistusta, sitten aikaraja. Ohjeen 2 tarkistusta hyväksytty erikseen. Tietojen säilyminen uudelleenkäynnistyksessä tarkistettu erikseen käsin. | Ei ajettu |
| Oletus | 22, katkesi kalenterin päivämäärävalintaan | 22, sama kohta |
| Kuvat | 8 uusinta-ajossa, katkesi katselimen näppäimiin. Ensimmäinen ajo katkesi heti tiedostoikkunaan. | 8, sama kohta |
| Regressiot | 7, katkesi näppäimistökohdistukseen | 7, sama kohta |

Ikkuna-, näppäimistö- ja kuormitustestejä ei ajettu teemavalinnan jälkeen.

### Synkronoinnin tila yläpalkissa

Yläpalkki näyttää synkronoinnista vain ongelmat, jotka vaativat käyttäjää. Tavallinen tila näkyy asetuksissa. Loikka.Tests 385/385. Piilotetulla työpöydällä tarkistettiin synteettisillä tiedoilla keskeytetty synkronointi (yläpalkki tyhjä) ja lukukelvoton palautuskoodi (ilmoitus näkyy). Onnistunutta ajoa oikeaan palveluun ei testattu.

### Pakettipäivitys ja tarkistusskriptit, 23.12.2026

Päivitetty: Microsoft.WindowsAppSDK 2.7.2, Microsoft.Windows.SDK.BuildTools 10.0.28000.3231, Microsoft.Data.Sqlite 11.0.1, System.Security.Cryptography.ProtectedData 11.0.1 ja MSTest 4.5.3. Synkronoinnin kaksi säännöllistä lauseketta saivat sekunnin aikarajan.

| Tarkistus | Tulos |
| --- | --- |
| `dc`, `ss`, `ql`, `db` | Puhtaat. `ql`: kaksi väärää polkuhälytystä merkitty perusteluineen koodiin. |
| `tc` ja `bc` | Loikka.Tests 385/385, kuvakoodekit 5/5, Release/x64-koonti 0 varoitusta ja 0 virhettä. |
| Paikalliset työkalut | 27/27 piilotetulla työpöydällä testiskriptien kopiolla. Yksi aiempi ajo kaatui, kun testiapuri osui lukittuun tietokantaan. Apuri odottaa nyt lukkoa enintään viisi sekuntia. |
| `sonar` | Laatuportti OK. Näkyvällä työpöydällä kaikki neljä UI-sarjaa hyväksytty, yhteensä 81 tarkistusta. Uuden koodin kattavuus 85,4 %, virheitä ja haavoittuvuuksia 0, ylläpidettävyyshuomautuksia 144. |
| `lc`, `sc` | Ei ajettu. |

Korjattu: profiilikuva säilyy, kun Tallenna painetaan heti valinnan jälkeen tai kun uusi valinta peruutetaan. Jälkimmäiselle ei ole omaa testiä. Ohjeen hakutesti odottaa nyt suodatusta. Testiapuri avaa pudotusvalikon uudelleen, jos se sulkeutuu ennen valintaa. Yksi ajo kaatui tähän, eikä sulkeutumisen syy varmistunut.

Ikkuna- ja kuormitustestejä ei ajettu päivityksen jälkeen. Asennuspakettia ei tehty uudelleen.

## Sonar-huomautusten korjaus, 23.12.2026

Kaikki 144 avointa ylläpidettävyyshuomautusta käytiin läpi koodissa. Pitkiä metodeja pilkottiin (tulos-, urheilija-, tavoite- ja kuvasivut, kaavio, synkronointi ja kuvapolun tarkistus) ja testien vertailut vaihdettiin MSTestin uusiin muotoihin. Sovelluksen toimintaa ei ollut tarkoitus muuttaa. Ainoa näkyvä muutos: synkronoinnin ristiriitanäkymä erottaa tiedot pilkulla.

| Tarkistus | Tulos |
| --- | --- |
| Sonarin C#-säännöt paikallisesti | 0 varoitusta (sama ajo ennen korjauksia: 53). Tuloksia ei lähetetty palveluun. |
| `bc` | Loikka.Tests 385/385, kuvakoodekit 5/5, Release/x64-koonti 0 varoitusta ja 0 virhettä. |
| `ss`, `ql` | Puhtaat. |
| Paikalliset työkalut | 27/27 piilotetulla työpöydällä. |
| Oletussarja | 28/28 piilotetulla työpöydällä. Päivämäärän valinta kalenterista oli kopiosta poistettu, joten kaksi päivämäärätapausta eivät testaa sitä. |
| Regressiot | 11/11 ajettua piilotetulla työpöydällä. Pois jätetty Escape-, kalenterinäppäin- ja kuvakatselun näppäimistötapaukset. |
| Kuvat | 8 hyväksytty, minkä jälkeen ajo pysähtyi: kuvakatselun näppäimet vaativat näkyvän työpöydän. |
| `sonar` | Laatuportti OK. Avoimia huomautuksia 0 (ennen 144), virheitä ja haavoittuvuuksia 0, uuden koodin kattavuus 85,6 %. Näkyvällä työpöydällä kaikki neljä UI-sarjaa hyväksytty, yhteensä 81 tarkistusta, mukana myös piilotetusta ajosta puuttuneet näppäimistö- ja kalenteritapaukset. Ensimmäinen yritys keskeytyi sovelluksen käynnistykseen, kun toisen projektin selaintestit kuormittivat konetta; mitään ei lähetetty. |
| `sc` | Puhdas (käyttäjän ajo). |
| `lc` | Käyttäjän ajossa 1 065 muotoiluvirhettä 11 tiedostossa, vain välilyöntejä ja rivinvaihtoja. Korjattu `dotnet format whitespace` -komennolla, minkä jälkeen `bc` meni läpi. `lc` pitää ajaa uudelleen. |

## Koodin yksinkertaistus, 23.12.2026

Kuollut koodi ja vain testien käyttämät apufunktiot poistettiin, toistuvat kohdat yhdistettiin ja turhia tietokantahakuja vähennettiin. Sovelluksen C#-koodi lyheni 9973 rivistä 9661 riviin sekä testit ja testiskriptit 6134 rivistä 5785 riviin.

Korjatut virheet: JSON-vienti ei enää ilmoita tietojen muuttuneen eikä käynnistä synkronointia, epäonnistunut ikkunan rakentaminen ei enää estä seuraavia ikkunoita, ja kalenteri näyttää huomisen kilpailulle "Huomenna". Viennin korjaukselle on uusi testi, kahdelle muulle ei. Yksi testi epäonnistui satunnaisesti, jos sekunti vaihtui kesken ajon; se on korjattu.

| Tarkistus | Tulos |
| --- | --- |
| `bc` | Loikka.Tests 386/386, kuvakoodekit 5/5, Release/x64-koonti 0 varoitusta ja 0 virhettä. |
| `ss`, `ql` | Puhtaat. `ql` lukee vain gitin seuraamat tiedostot, joten sama säännöstö ajettiin erikseen 12 uudelle C#-tiedostolle: 0 löydöstä. |
| Node-migraatiogeneraattori | 2/2 |
| Kuvat | 11/11 näkyvällä työpöydällä 24.12. |
| Paikalliset työkalut | 27/27 näkyvällä työpöydällä 24.12. |
| Regressiot | 14/14 näkyvällä työpöydällä 24.12., mukana näppäimistötapaukset. |
| Oletussarja | 29/29 näkyvällä työpöydällä 24.12., mukana päivämäärän valinta kalenterista. |
| Ikkuna ja näppäimistö | 4/4 näkyvällä työpöydällä 24.12. |
| Kuormitus | 1/1 näkyvällä työpöydällä 24.12. Nopeutta ei verrattu aiempaan. |
| Piilotettu työpöytä 23.12. | Regressiot 11/11 ja oletussarja 28/28. Kuvasarja katkesi 8 tapauksen jälkeen, kun Windows kaatui ajon aikana (bugcheck 0x3B). Syytä ei selvitetty. |
| `lc`, `sc` | Puhtaat 24.12. (käyttäjän ajo). `lc`: 0 muotoiltavaa tiedostoa 106:sta. `sc`: 0 löydöstä, ei haavoittuvia paketteja. |
| `sonar` | Käyttäjän ajo 24.12.: laatuportti OK, kattavuus 87,0 %, toisto 0,0 %, UI-sarjoissa 81 tarkistusta hyväksytty. Kaksi ylläpidettävyyshuomautusta (S2365 ja S1192) korjattu ajon jälkeen; koonti 0 varoitusta ja testit 386/386 ja 5/5. Korjausten jälkeen ei uutta `sonar`- tai UI-ajoa. |

## CodeRabbit-katselmus, 24.12.2026

Koko Windows-koodi skannattiin CodeRabbitilla: 124 tiedostoa, 9 löydöstä ja 26 vahvistamatonta epäilyä. Skannauksesta jätettiin pois kuvat, dokumentit ja LegacyV20-aineisto. Jokainen löydös tarkistettiin koodista ennen muutoksia. Aidot viat korjattiin, muut hylättiin.

Korjatut virheet:

- Kilpailun muokkaus loi osallistujarivit uudelleen, joten synkronointi näki ne poistettuina ja uusina. Muuttumattomat rivit säilyvät nyt.
- Synkronoinnin aikana tehty paikallinen muutos saattoi estää tallennuksen. Se säilyy nyt ja lähtee seuraavalla kerralla. Sama osallistuja, joka on lisätty kummassakin laitteessa, yhdistetään yhdeksi riviksi.
- Synkronointi ja varmuuskopion palautus eivät voi enää osua päällekkäin.
- Jos nykyisen aineiston siirto palautuksessa epäonnistui, jäljelle jäänyt palautuspäiväkirja esti uuden yrityksen uudelleenkäynnistykseen asti.
- Jos Drive-siirron väliaikaisen kansion poisto epäonnistui, seuraavat siirrot jäivät odottamaan.
- Drive-palautus katkaisi kuvapolun, jonka alikansiolla oli sama nimi kuin kuvakansiolla.
- Synkronointiristiriidan valinta saattoi unohtua, jos synkronointi oli juuri käynnissä.
- Uuden moniottelun sai tallennettua nollalla pisteellä, ja lomake vaati erillisen tuloksen, jota ei käytetty.
- Kuvan poisto diaesityksen aikana saattoi poistaa seuraavan kuvan.
- Hylätty vanhojen tietojen siirto jätti kopion levylle.
- Asennus ei salli enää yksittäisen tiedoston ohittamista, ja poisto keskeytyy ennen muutoksia, jos Loikka on auki.
- `tools`-skriptit ilmoittivat onnistumisesta, vaikka yhteinen tarkistustyökalu puuttui.
- Synkronointi pysähtyi JSON-tuonnin jälkeen, jos tuodun profiilikuvan tiedosto ei ollut koneella. Kuva haetaan nyt saman urheilijan tiedoista synkronoinnista, eikä puuttuvaa tiedostoa tulkita poistetuksi kuvaksi. Vika löytyi skannausten jälkeen omassa tarkistuksessa.
- JSON-tuonti tyhjensi urheilijan profiilikuvan, jos tiedostossa ei ollut kuvaa, kuten Androidin viennissä. Synkronointi poisti kuvan sen jälkeen myös puhelimesta. Nykyinen kuva säilyy nyt samalla urheilijalla. Kahden vanhan testin odotus muutettiin vastaamaan tätä.

| Tarkistus | Tulos |
| --- | --- |
| Loikka.Tests | 403/403, joista 17 uutta. Uudet testit koskevat synkronointia, palautusta, Drive-siirtoa ja kilpailun osallistujia. |
| Kuvakoodekit | 5/5 |
| Release/x64-koonti | 0 varoitusta ja 0 virhettä |
| Node-migraatiogeneraattori | 2/2 |
| Asennusskripti | Kääntyy ilman varoituksia testitiedostoilla. Asennusta tai poistoa ei ajettu, eikä uutta asennuspakettia tehty. |
| Uusintaskannaus | 24 muutettua tiedostoa, 2 löydöstä ja 4 vahvistamatonta epäilyä. Yksi löydös korjattiin (diaesityksen kohta poiston jälkeen), muut hylättiin. JSON-tuonnin korjauksia ei ole skannattu. |
| Lint ja tietoturva | `lc` ja `sc` ilman löydöksiä. |
| Ei ajettu | Käyttöliittymäsarjat ja `sonar`. Moniottelulomakkeen, kuvakatselimen, asetussivun ja ristiriitavalinnan muutoksia ei ole kokeiltu avatussa sovelluksessa. Synkronointia kahden laitteen välillä ei ajettu. |

Raakatulokset ovat tiedostoissa `reports/coderabbit-windows-20261224.ndjson` ja `reports/coderabbit-windows-korjaukset-20261224.ndjson`.

## Auditoinnin korjaukset, 25.12.2026

Release/x64 rakennettiin paikallisesta työpuusta .NET SDK 10.0.405:llä. Koonti onnistui ilman varoituksia tai virheitä. Testeissä käytettiin erillisiä synteettisiä aineistoja.

| Tarkistus | Tulos |
| --- | --- |
| Loikka.Tests | 412/412. Mukana ovat monipoiston ja kuvien uudelleenliittämisen peruutus virheessä, palautuksen paikallinen avain ja taukoasetus, synkronoinnin muutostarkistus, Cooperin yksikkö ja moniottelun kehämäiset viittaukset. |
| Windowsin kuvakoodekit ja Node 26.15.1:n migraatiotestit | 5/5 ja 2/2. Yhtään testiä ei ohitettu. |
| Windowsin käyttöliittymä | 87/87. Perusajo 29, paikalliset työkalut 27, kuvat 11, regressiot 15, ikkuna ja näppäimistö 4, kuormitus 1. Ikkunatesti 144 DPI ja tekstikerroin 1. Kaikki 17 sovellusprosessia sulkeutuivat. |
| SQLite | Neljä suodatettua kyselyä käytti indeksejä kuormitusaineistossa. Tunnisteilla 1, 2 ja 999999 tulos ja järjestys vastasivat koko taulusta suodatettuja rivejä. Eheys- ja viiteavaintarkistukset läpäistiin. |
| Synkronointipalvelu paikallisesti | Muistissa toiminut SQLite varmisti puuttuvan kuvan vastauksen, tallennuksen, saatavuuskyselyn ilman kuvasisällön lukua, 524 316 tavun tarkan palautuksen ja päiväkirjan version tarkistuksen. |

Kuormitusajossa oli 5 079 tulosta ja 1 005 pientä kuvaa. Viiden käynnistyksen mediaani tulossivulle siirtymisessä oli 295 ms ja suurin arvo 308 ms. Tarkistettiin kaikkien kahdeksan toiminnon mediaanit ja maksimit 40 mittauksesta. Aikoihin sisältyy käyttöliittymäautomaatio. Ajo ei mittaa nopeuseroa aiempaan versioon.

Kaikkien kuuden käyttöliittymäajon tunnisteet vastasivat tarkistettua koontia. Loikka.App.dll-tiedoston SHA-256 oli E5B15E2FA7820B069A60CC65FDDCB0E7907222784909DC70E7EF8D2C438A37E6 ja Loikka.App.pri-tiedoston ED5FC1CBE0C4C784F0466274EA2643B4B3831013D4FCAC9228347538556C700E.

Drive ja laitteiden synkronointi tarkistettiin paikallisilla testipalveluilla. Oikeaa Google-tiliä, puhelinta, tuotantopalvelua tai asennuspakettia ei käytetty. Vanhan aineiston aktivoinnin taukoasetus tarkistettiin palautustestillä. Koko siirtoa ei ajettu käyttöliittymästä.

## Toistuvan työn ja koodin karsinta, 25.12.2026

Release/x64-koonti valmistui ilman varoituksia tai virheitä. Loikka.Tests läpäisi 415/415 testiä, Windowsin kuvakoodekit 5/5 ja Node-migraatiotestit 2/2. Uudet tarkistukset kattoivat muun muassa saman päivän tulosten järjestyksen, saman kuvan valinnan eri kirjainkoolla sekä tietokannan päivityssääntöjen säilymisen kuvapolkujen muunnoksessa.

Julkaistulla ohjelmalla läpäistiin 87/87 käyttöliittymätarkistusta. Perusajossa oli 29 tarkistusta, paikallisissa työkaluissa 27, kuvissa 11, regressioissa 15, ikkunassa ja näppäimistössä 4 ja kuormituksessa 1. Peruutus säilytti tuloslistan sivun, suodattimet ja valinnan. Ikkunatesti tehtiin 144 DPI:n näytöllä tekstikertoimella 1.

Kuormituksessa oli 5 079 tulosta ja 1 005 pientä kuvaa. Kaikki viisi JSON-vientiä sisälsivät koko tulosmäärän. Ohjelma ja tietokannan lukot vapautuivat joka kierroksella. Tulossivulle siirtymisen mediaani oli 294 ms ja enimmäisaika 315 ms. Mittaus sisältää automaation ajan.

Kaikki kuusi käyttöliittymäajoa ja asennuspaketin tiedostoluettelo vastasivat samaa Loikka.App.dll-tiedostoa (SHA-256 `D0B654F3E6A42D41244FC64C21AF6CC23502487D0E6FE8FD3C5B2EBBC633593D`). NSIS-paketin versio oli 1.0.0. Ristiriitainen versio 9.9.9 hylättiin. Pakettia ei asennettu. Testiaineisto oli synteettistä, ja Drive sekä synkronointi tarkistettiin paikallisilla testipalveluilla.

## Korjaukset ja aiempien raporttien tulkinta

28.10. yöajo korjasi JSON-tuonnin vahvistuksen ja kirjoituksen käyttämään samaa kerran luettua aineistoa, negatiivisen historiallisen lähtöarvon prosenttimuutoksen sekä tavallisen tuloksen luvattoman moniottelumuunnoksen. Lisäksi korjattiin kaksi testiapurin kohdistusongelmaa. Lopputulos oli tuolloin 360 yksikkötestiä.

29.10. jatkokorjaus normalisoi uuden JSON-viennin turvalliset omien kuvien polut, lisäsi validoinnin ennen tuonnin vahvistusta, näytti asetusten palautuskopion polun ja mahdollisti uuden sulkemisen poikkeuksen jälkeen. Nämä korjaukset ja 370 testin lopputulos korvaavat yöraportin samojen kohtien avoimet tai muuttamatta jätetyt tilat. Vanhoja raportteja säilytetään historiallisina, ei rinnakkaisina nykytiloina.

Vanhoissa JSON-tiedostoissa olevat absoluuttiset tai hallitsemattomat kuvapolut hylätään edelleen. JSON ei kuljeta kuvatiedostoja eikä ole täydellinen varmuuskopio.

15.10. F01–F11-korjaukset koskivat muun muassa lajikohtaista kehitysnäkymää, urheilijasivun alustusta, kuvakatselun fokuskiertoa, työalueeseen sopivaa ikkunakokoa, kaavioiden päivämääriä, kalenterin numeronäppäimiä, kausivertailua, moniottelun erittelyä ja suodattimia. Yksityiskohdat ovat arkiston `fixes-20261015/REPORT.md`-tiedostossa. Epäonnistuneita alkuajoja ei ole muutettu jälkikäteen läpäistyiksi.

## Skaalaus ja suorituskyky

15.10. R3:n kuusi todellista Windows-skaalausajoa kattoivat pääsivut, urheilijavälilehdet, editorit, kuvakatselun ja ohjeen maksimi- ja minimi-ikkunassa. Kolme erillistä kaavioajoa tarkisti näkyvien päivämäärien geometrian 200 % tekstillä. Niiden kolme loppukuvaa on säilytetty arkistoon. Myös dialogien näppäimistökierrosta on historiallinen kuitti. Näkymätallenteiden lukumäärä ei ole testitapausten määrä.

28.10. rajattu kuormitusajo käytti 5 079 tulosta ja 1 005 kuvariviä, pääosin pieniä 16 × 10 pikselin synteettisiä kuvia. Viiden kierroksen p50/p95: käynnistys 728/890 ms, tulossivu 268/323 ms, tilastot 195/331 ms, galleria 158/214 ms ja JSON-vienti valitsimineen 1 887/2 503 ms. Suurin erillisesti näytteistetty yksityinen muisti oli noin 165 MiB. Erillisessä JSON-kokeessa 10 000 rivin tuonti kesti 884 ms. Nämä eivät ole kylmän välimuistin, suurten kamerakuvien, enimmäiskapasiteetin tai vanhaan sovellukseen verratun nopeuden hyväksyntöjä.

## Avoimet rajat

Oikean Google-tilin Drive-varmuuskopiointi ja pilvipalautus eivät ole läpäisseet live-hyväksyntää. Aiempi kirjautuminen pysähtyi poistettuun OAuth-asiakkaaseen ja käyttäjä siirsi asian myöhemmäksi; kuitti kertoo, ettei tunnuksia syntynyt eikä pilvivarmuuskopioita ladattu. Mock-testit eivät muuta tätä tilaa.

Täysi julkaisukriteeristö, Narratorin puhe, suurikontrastinen tila, usean näytön sekoitetut DPI:t, puhtaan koneen asennus ja allekirjoitus eivät ole tämän aineiston perusteella valmiiksi todennettuja. Kuvakatselun taustaklikkaus ja kaikki suurten/vioittuneiden kuvien tai käyttöoikeusvirheiden yhdistelmät eivät myöskään ole kattavasti todennettuja. Uusimman koonnin koko skaalausmatriisia ei ole uusittu. Siivouksessa ei avattu käyttäjän tietokantaa eikä käynnistetty sovellusta.

## Säilytettävät sovellukset ja työkalut

- Asennettu vanha Loikka: `%LOCALAPPDATA%\Loikka\loikka-temp.exe`. Työpöydän ja Käynnistä-valikon pikakuvakkeet osoittavat tähän olemassa olevaan tiedostoon. Koko asennus ja AppData-tiedot ovat siivouksen ulkopuolella.
- Uusin löytynyt WinUI-kehitysversio riippuvuuksineen: koko `C:\Dev\Loikka\native\Loikka.App\bin\x64\Release`-hakemisto. EXE on alikansiossa `net10.0-windows10.0.26100.0\win-x64\Loikka.App.exe`. Tiedoston viimeinen kirjoitusaika oli 29.10.2026 klo 11.43; sitä ei väitetä identtiseksi aiemman testikoontiversion kanssa.
- Uudempi natiivi asennuspaketti: `C:\Dev\Loikka\.native-artifacts\installer-r2\Loikka.Native.Beta-1.0.0-x64-setup.exe`, manifesti ja asennuskuitit. Vanhempi `installer`-kansion paketti kuuluu poistoluetteloon.
- Vanhan toteutuksen asennuspaketti: `C:\Dev\Loikka\Loikka_1.0.0_x64-setup.exe`. Säilytetään erillisen toteutuksen palautus-/asennuspakettina.
- NSIS-kääntäjä, projektin lähdekoodi ja testiaineistot, pienet `baseline`-lähdekopiot sekä erilliset testiapurien lähteet säilyvät. Henkilökuvat, tunnustiedosto ja Git-historia eivät kuulu poistoon.

## Alkuperäinen näyttö ja siivous

Arkisto: `C:\Dev\Loikka\.native-artifacts\retained-evidence-20261030.zip`. Se sisältää 784 alkuperäistä tiedostoa ja `ARCHIVE_MANIFEST.json`-luettelon. Jokainen tiedosto tarkistettiin SHA-256-vertailulla arkistosta luettuna. Arkiston koko on 2 433 516 tavua. Alkuperäiset projektin suhteelliset polut säilyvät arkiston sisällä.

Keskeiset arkistopolut:

- `.native-artifacts/coderabbit-fixes-20261029-030611/REPORT.md`, `tests/final-unit/*.trx`, `ui/*/evidence/receipt.json` ja `final-artifact.json`.
- `.native-artifacts/overnight-20261028-222334/REPORT.md`, `FINDINGS.md`, `COVERAGE.csv`, testitulokset ja suorituskykymittaukset.
- `.native-artifacts/fixes-20261015/REPORT.md`, `matrix-summary.json`, kaavioiden loppukuvat, hyväksyntä- ja tietokantakuitit.
- `.native-artifacts/release-receipt.json`, live-Driven estekuitti sekä asennus- ja prosessisiivouksen tulokset.
- `reports/sonar-final-qualitygate.json`, `reports/sonar-final-task.json` ja historialliset tarkistuslokit.
- Aiempi `native/Loikka.UiTests/README.md`, yöajon suunnitelma ja migraation tilakirja.

Arkisto ei ole koko projektin varmuuskopio. Se ei sisällä poistettavia ohjelmakopioita, selaimia, valtaosaa kuvakaappauksista ja UIA-puista eikä synteettisiä testitietokantoja. Vanhojen raporttien linkit tällaisiin tiedostoihin jäävät historiallisiksi viitteiksi. Uudet testitulokset päivitetään tähän yhteenvetoon; vanhoja ajoja ei yhdistetä uuden version hyväksyntäväitteeksi.

Poistoluettelo on `C:\Dev\Loikka\.native-artifacts\cleanup-20261030.json` ja komento `C:\Dev\Loikka\tools\Clear-LoikkaArtifacts.ps1`. Ilman `-Apply`-valitsinta komento vain tarkistaa ja esikatselee; poistaminen jää käyttäjän ajettavaksi. Luettelo kattaa 18 190 tiedostoa, 4 347 672 171 tavua (noin 4,05 GiB). Arkisto ja poistoluettelo vievät yhteensä noin 5,52 MiB. Skripti säilyttää uudet tiedostot ja keskeyttää, jos luetteloitu olemassa oleva tiedosto on muuttunut. Poistossa tyhjentyvät hakemistot poistetaan vain tyhjinä.

Poistoskiptin PowerShell-syntaksi ja koko projektin poistamaton esikatselu läpäisivät. Erilliseen synteettiseen kansioon suunnitellun poistotestin käynnistäminen estettiin automaattisessa hyväksyntätarkistuksessa; poistavaa testiajoa ei tehty. Projektista ei ole tämän valmistelun aikana poistettu tiedostoja.
