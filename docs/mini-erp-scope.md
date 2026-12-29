# Fushëveprimi i Mini ERP

Projekti universitar modelon biznese të vogla me nga një magazinë dhe valutë EUR.
Çdo biznes i regjistruar rishtazi ka hapësirë të izoluar dhe staf të vetin.

| Fusha | Implementimi |
| --- | --- |
| Hyrja dhe qasja | Katër role, sesione me cookie, verifikim CSRF, konfigurim biznesi, staf dhe rikuperim me kod privat |
| Klientët | Kërkim, shtim, ndryshim dhe fshirje sipas rolit |
| Furnitorët dhe produktet | Katalog PostgreSQL, SKU unik, status aktiv, stok minimal dhe sinjalizim |
| Blerjet dhe shitjet | Rreshta të normalizuar, draft, rezervim, konfirmim, anulim, postim, historik stoku, kthime dhe kreditnota |
| Dokumentet | Faturat dhe kreditnotat PDF; status i pagesës dhe afat |
| Pagesat | Arkë ose bankë, pagesa të pjesshme, saldot e palëve, mbrojtje ndaj pagesave mbi saldo dhe kundërregjistrime |
| Kontabiliteti | Ditari automatik dhe manual, plani kontabël, periudhat, libri kryesor, bilanci provues |
| Raportet | Pasqyra e të ardhurave, bilanci dhe TVSH-ja demonstrative (0%, 8%, 18%) |
| Inventari | Kosto mesatare, vlerë stoku, stoku i rezervuar/disponueshëm, numërime fizike dhe rregullime kontabël |
| Aktivitetet | Historik i veprimeve të suksesshme, me filtrim sipas modulit, përdoruesit dhe datës |
| Analitika | Tregues financiarë, grafikë mujorë, lëvizje neto të parasë, rentabilitet dhe eksport CSV |

## Llogaritë shembull

| Kodi | Llogaria | Kodi | Llogaria |
| --- | --- | --- | --- |
| 1000 | Arka | 1010 | Banka |
| 1100 | Klientët | 1200 | Inventari |
| 1300 | TVSH e zbritshme | 2000 | Furnitorët |
| 2100 | TVSH e pagueshme | 3000 | Kapitali |
| 3100 | Fitimi i bartur | 4000 | Shitjet |
| 5000 | Kostoja e shitjes | 5100 | Qiraja |
| 5200 | Shërbimet | 5300 | Shpenzime të tjera |
| 5400 | Rregullime të inventarit | | |

Kodet janë zgjedhje pedagogjike. Dokumentet ruajnë emrat, çmimet dhe totalet
historike. Stoku i disponueshëm është stoku fizik minus rezervimet.
Postimi përdor transaksione dhe ditari i postuar kërkon debit të barabartë
me kredit; korrigjimet bëhen përmes rrjedhave të dedikuara.

## Skenar për pranimin e rrjedhës së plotë

Në një biznes fiktiv të ri pa TVSH: regjistro blerje 100 EUR, shitje 150 EUR të
gjithë mallit, arkëtim 40 EUR dhe pagesë furnitori 30 EUR (të dyja në bankë).

| Përshkrimi | Pritet (EUR) |
| --- | ---: |
| Klientët | 110 |
| Furnitorët | 70 |
| Banka | 10 |
| Inventari | 0 |
| Të ardhurat | 150 |
| Kostoja | 100 |
| Fitimi para tatimit | 50 |

Aktivet 120 EUR barazohen me detyrimet 70 EUR dhe fitimin 50 EUR.
Përveç rrjedhës së rregullt duhen provuar mungesa e stokut, postimi i dyfishtë,
periudha e mbyllur, kthimi dhe kërkesat nga role pa leje.

## Kufijtë e projektit

Nuk përfshin paga, prodhim, shumë magazina, faturim fiskal të certifikuar,
dorëzim automatik të deklaratave tatimore, integrim me banka ose audit ligjor.
TVSH-ja është model demonstrues. Kontrolli i testimit, kopjet rezervë,
rikthimi, dokumentimi akademik dhe prezantimi janë pjesë e përgatitjes
për dorëzim; shih [kontrollin përfundimtar](phase-9-release-readiness.md).
