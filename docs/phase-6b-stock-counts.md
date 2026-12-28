# Faza 6B — Numërimi fizik dhe rregullimi i inventarit

## Rrjedha e punës

- Në Magazina, administratori, kontabilisti dhe magazinieri mund të regjistrojnë numërimin e një produkti aktiv me datë, sasi fizike, sasi në sistem dhe arsye.
- Drafti ruan produktin, SKU-në, gjendjen, ID-në e lëvizjes së fundit, vlerën kontabël dhe autorin. Nuk ndryshon stokun. Kërkesat e përsëritura me të njëjtën UUID nuk krijojnë draft të dyfishtë.
- Vetëm administratori dhe kontabilisti mund të postojnë ose anulojnë draftin. Magazini nuk shfaq kostot ose vlerat. Shitësi nuk ka akses në endpoint-et e numërimit.
- Postimi refuzohet nëse ka lëvizje të reja (edhe nëse sasia kthehet në të njëjtën vlerë), periudha është mbyllur, produkti është joaktiv, data paraprin lëvizje të mëvonshme, ose sasia fizike është nën rezervimet.
- Numërimi pa diferencë postohet pa lëvizje stoku dhe pa ditar. Një draft i anuluar nuk ndryshon gjendjen. Regjistrimet e postuara nuk ndryshohen/anulohen nga API; për gabime krijohet një numërim i ri në datë të vlefshme.
- Versioni aktual mbështet një produkt për numërim dhe deri në katër shifra dhjetore (deri në 9,999,999,999.9999). Nuk është sistem me lote ose magazina të shumëfishta.

## Kontabilizimi

Skema ilustruese e llogarive të projektit (jo skemë ligjore e certifikuar) shton 5400 — Rregullime të inventarit. Mungesa ul sasinë/vlerën me koston mesatare aktuale, debit 5400 / kredit 1200. Teprica debit 1200 / kredit 5400; përdor koston mesatare kur ka vlerë të njohur, përndryshe kontabilisti jep kosto pozitive të verifikuar. Teprica zvogëlon shpenzimet neto; nuk trajtohet si shitje. Nuk krijohet pagesë ose TVSH. Vlera e lëvizjes rrumbullakohet në cent; për lëvizje me vlerë zero ruhet vetëm sasia. Kur stoku shkon në zero, hiqet e gjithë vlera dhe kostoja mesatare bëhet zero.

Postimi, lëvizja e stokut dhe ditari kryhen në një transaksion serializable me të njëjtin bllokim të periudhave si dokumentet. Konfliktet e njëkohshme kthehen me HTTP 409; rishiko gjendjen para riprovimit. Burimi i ditarit është stock-count:ID. Një indeks unik lejon vetëm një lëvizje për numërim.

## API

- GET /api/stock-counts?beforeId=... (50 regjistrime), GET /api/stock-counts/{id}
- POST /api/stock-counts: requestId (UUID), productId, date, expectedStock, countedStock, reason.
- POST /api/stock-counts/{id}/post: { "unitCost": null } ose kosto pozitive kur kërkohet.
- POST /api/stock-counts/{id}/cancel: pa trup.
- GET /api/stock-movements: stockCountId kur burimi është numërimi; documentId është null për këto lëvizje. Lëvizjet ekzistuese të dokumenteve dhe kreditnotave mbeten të pandryshuara.

## Migrimi

Migrimi 20261229130000_AddStockCounts shton tabelën stock_counts, kolonën StockCountId dhe llogarinë 5400 në skemën erp dhe skemat e bizneseve ekzistuese. Skemat e reja të bizneseve përfshijnë të njëjtin SQL gjatë regjistrimit. Mos ri-ekzekuto erp.sql mbi databaza ekzistuese. Bëj backup dhe testim të rikthimit para migrimit online. Kthimi mbrapsht përmes Down është qëllimisht i bllokuar për të mos fshirë historikun financiar.

## Skenari demo

Pas blerjes BL-001, Laptop Demo: 5 njësi × 350 EUR = 1,750 EUR.
Numëro 4, ruaj draftin dhe kontrollo se stoku ende është 5. Posto si administrator: 4 njësi, vlerë 1,400 EUR; historiku shfaq -1 / -350 EUR. Ditari debit 5400 dhe kredit 1200 për 350 EUR; bilanci provues duhet të jetë i balancuar.
Kontrollo edhe numërimin pa diferencë (4 → 4), tepricën (4 → 5), dhe anulimin e një drafti. Përdor vetëm databazën lokale demo/review.
