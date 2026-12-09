# Fushëveprimi i Mini ERP

Projekti universitar modelon një biznes me një magazinë dhe përdor EUR.

| Fusha | Gjendja |
| --- | --- |
| Hyrja dhe qasja | Katër role, sesion me cookie, menaxhim llogarish dhe ndryshim fjalëkalimi |
| Klientët | Listim, shtim, ndryshim dhe fshirje sipas rolit |
| Furnitorët dhe produktet | Katalog i lidhur me PostgreSQL, menaxhim nga administratori dhe shikim sipas rolit |
| Blerjet dhe shitjet | Tabela të përgatitura. Rrjedha e punës dhe API-ja janë në plan |
| Kontabiliteti dhe pagesat | Tabela, llogari shembull dhe rregulla të databazës. Postimi dhe raportet janë në plan |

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

Kodet janë zgjedhje pedagogjike për ushtrim. Kur të ndërtohet postimi automatik, këto kode mund të lidhen me transaksionet përkatëse.

## Rregullat për fazën e ardhshme

- Dokumentet do të ruajnë emrat, çmimet dhe totalet e përdorura në momentin e regjistrimit. Blerja lidhet me furnitorin dhe shitja me klientin.
- Stoku i disponueshëm do të jetë stoku fizik minus rezervimet. Kostoja mesatare do të bazohet në vlerën e inventarit.
- Postimi duhet të ruajë dokumentin, stokun dhe ditarin brenda një transaksioni. Pagesat duhen mbrojtur nga dyfishimi dhe nga shumat mbi mbetje.
- Në databazë periudhat nuk mund të mbivendosen. Ditari kërkon të paktën dy rreshta dhe debit të barabartë me kredit. Një ditar i kryer ruhet; korrigjimi planifikohet me kundërregjistrim.
- Llogaritja dhe deklarimi tatimor, faturimi fiskal, kreditnotat e pjesshme dhe rikuperimi i fjalëkalimit mbeten punë të veçanta.

## Skenar për pranimin e rrjedhës së plotë

Ky skenar është për fazën pasi të lidhen blerjet, shitjet, pagesat dhe ditari. Nis me saldo zero dhe pa TVSH. Regjistro blerje 100 EUR, shitje 150 EUR të të gjithë mallit, arkëtim 40 EUR dhe pagesë furnitori 30 EUR.

| Përshkrimi | Pritet (EUR) |
| --- | ---: |
| Klientët | 110 |
| Furnitorët | 70 |
| Banka | 10 |
| Inventari | 0 |
| Të ardhurat | 150 |
| Kostoja | 100 |
| Fitimi | 50 |

Aktivet 120 EUR barazohen me detyrimet 70 EUR dhe fitimin 50 EUR. Përveç rrjedhës së rregullt duhen provuar mungesa e stokut, postimi i dyfishtë, periudha e mbyllur, kthimi dhe kërkesat nga role pa leje.
