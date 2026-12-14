# Faza 2 – Pagesat (për verifikim lokal)

Përditësim mbi Phase 1. Nuk kërkon migrim të ri: përdor `erp.payments` dhe tabelat ekzistuese të ditarit. Kërkon skemën e normalizuar të fazës 1. Përpara përdorimit në databazë me pagesa të vjetra, pajtoni secilën pagesë me ditarin; kjo paketë është për databazën demo të pastër.

## Implementimi
- Vetëm administratori dhe kontabilisti kanë qasje në API dhe në modulin Pagesat.
- Pagesa lidhet me një dokument të postuar. Një dokument mund të ketë shumë pagesa; vetëm pagesat aktive llogariten në saldo.
- Shuma pozitive me dy decimale, jo mbi saldon; data nuk paraprin dokumentin dhe nuk bie në periudhë të mbyllur.
- UUID i kërkesës është unik. Riprovimi me të njëjtën përmbajtje kthen pagesën ekzistuese; ripërdorimi me përmbajtje tjetër refuzohet. Konfliktet e serializimit kthehen si HTTP 409. Pas gabimit të rrjetit, verifiko historikun përpara se të krijosh kërkesë tjetër.
- Pagesa dhe ditari ruhen në një transaksion serializable. Kontrolli i balancës në databazë kryhet në commit.
- Arkëtim: debit 1000/1010, kredit 1100. Pagesë furnitori: debit 2000, kredit 1000/1010.
- Kundërregjistrimi krijon ditar të veçantë me anët e këmbyera dhe shënon pagesën Reversed; nuk fshin historikun. Data ruhet në ditarin e kundërregjistrimit. Ripërsëritja nuk krijon ditar të dytë.
- Lista dhe historiku kanë pagination prej 50 rreshtash. Saldoja është aktuale, jo raport historik sipas një date.

## Testet
Janë shtuar dy skenarë integrimi: blerje 100, shitje 150, arkëtim 40 dhe pagesë 30; teston saldot, kodet kontabël, riprovimet, refuzimin e tejpagesës, rolet, kthimin dhe pagesën e plotë. Testi i dytë kontrollon dy pagesa konkurruese prej 60 kundrejt borxhit 100. Numri i pritur i rasteve: 39 (37 + 2). Nuk janë ekzekutuar në mjedisin e krijimit të paketës.

## Instalimi lokal
Ndalo backend/frontend. Kopjo vetëm skedarët në ZIP në rrënjën ekzistuese. Mos ndrysho `CatalogTests.cs` ose versionin e paketës Microsoft Identity 10.0.16 (të përditësuara tashmë lokalisht). Mbaj backup të skedarëve të ndryshuar. Ekzekuto `dotnet test MiniERP.sln` me variablën e testimit që drejtohet ekskluzivisht në mini_erp_tests. Në frontend ekzekuto `npm run build` dhe `npm run lint`. Pastaj rinis aplikacionin me të njëjtën konfigurim mini_erp_demo.

## Kufizime
Nuk përfshin parapagime, alokime në shumë dokumente, kufizime për saldo negative të arkës/bankës, TVSH, raporte historike, migrim të pagesave të vjetra, ose deklarim fiskal. Rishikimi i sigurisë dhe testimi në instalim real mbeten detyra të ndara. Mos vendos në prodhim pa rishikim dhe prova të ekzekutuara.
