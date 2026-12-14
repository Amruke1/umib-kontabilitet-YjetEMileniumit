# Faza 3B2 — Periudhat dhe libri kryesor

## Instalimi dhe kufizimet

Ky përditësim zbatohet mbi Fazën 3B1. Nuk zëvendëson skedarët e projekteve .csproj, rregullimet e CatalogTests apo konfigurimet lokale. Nuk ka migrim të ri SQL. Databaza demo dhe dokumentet ekzistuese ruhen. Kryeni backup të kodit para instalimit; mos përdorni databazën demo për testet automatike.

## Periudhat

Administratorët dhe kontabilistët mund të krijojnë periudhë me datë fillimi dhe mbarimi (të dyja përfshihen), ta mbyllin dhe ta rihapin. Periudhat nuk mund të mbivendosen; PostgreSQL ka edhe kufizimin EXCLUDE. Krijimi i një periudhe identike kthen periudhën ekzistuese. Nuk ka fshirje ose ndryshim të kufijve. Datat jashtë periudhave të mbyllura vazhdojnë të lejohen. Mbyllja nuk është mbyllje vjetore e llogarive: nuk krijon regjistrim për transferimin e fitimit.

### Konkurrenca

Të gjitha rrjedhat ekzistuese të postimeve (blerjet, shitjet, pagesat dhe kundërregjistrimet e pagesave, ditari manual dhe kundërregjistrimet e tij) marrin `LOCK TABLE erp.periods IN SHARE MODE` si komandën e parë brenda transaksionit Serializable, përpara leximit të të dhënave. Menaxhimi i periudhave merr `SHARE ROW EXCLUSIVE MODE` në ReadCommitted. Dy postime mund të vazhdojnë paralelisht, por ndryshimet e periudhave dhe postimet presin njëri-tjetrin. Ky kontroll mbulon rrjedhat e aplikacionit; SQL i privilegjuar që anashkalon API-në nuk mbulohet nga kontrolli i aplikacionit. Nuk është shtuar audit log për ndryshimet e periudhave në këtë fazë.

## Libri kryesor

Kartela e llogarisë lexon vetëm ditarët e vulosur. Saldoja fillestare është shuma debit minus kredit para fillimit të intervalit; saldoja rrjedhëse përditësohet në rendin (datë, ID e ditarit, ID e rreshtit). Saldoja përfundimtare = saldo fillestare + debit - kredit. Transaksioni RepeatableRead mban një snapshot të përbashkët për të gjitha pyetjet. Saldo pozitive shënon debit; negative shënon kredit. Intervalet me më shumë se 5000 rreshta refuzohen, nuk shkurtohen në heshtje. CSV eksporton kartelën e ngarkuar, me UTF-8 BOM, presje si ndarës dhe mbrojtje nga formulat në fushat tekstuale. Për shuma jashtë precizionit të sigurt të JavaScript, raportimi/eksporti duhet kaluar në format numerik server-side; backend-i llogarit me decimal.

## Testet e reja

- Krijimi, mbivendosja, lejet, mbyllja, rihapja dhe kundërregjistrimi në periudhë të mbyllur.
- Kartela, saldoja fillestare, lëvizjet në kufijtë e datave, saldoja rrjedhëse dhe pajtimi me bilancin provues.
- Postimi gjatë një mbylljeje konkurruese: verifikim i pritjes së lock-ut dhe refuzimit pas mbylljes.

## Skenari demonstrues

1. Në `mini_erp_demo`, krijo periudhën 01.12.2026–31.12.2026. Mbylle dhe provo një ditar manual testues prej 1 EUR më 14.12.2026. Ai duhet refuzuar. Mos e riposto pas rihapjes; rihap periudhën për fazat e ardhshme.
2. Libri kryesor → 1010 Banka → 01.12.2026–31.12.2026. Me skenarin ekzistues dhe kundërregjistrimin 9.99 EUR, saldo fillestare 0, debit 249.99, kredit 64.99, saldo përfundimtare 185 EUR debit. Eksporto CSV dhe kontrollo që përmban rreshtat dhe totalet.
3. Bilanci provues duhet të mbetet 664.98 EUR debit dhe kredit.

## Verifikimi lokal

`dotnet test MiniERP.sln` me lidhjen e dedikuar `MINIERP_TEST_DATABASE_CONNECTION` (mini_erp_tests), pastaj `npm run build` dhe `npm run lint` nga frontend. Priten 46 teste (43 ekzistuese + 3 të reja). Verifikoni realisht rezultatet, përfshirë skenarin konkurrues; ky paketim nuk është kompiluar me .NET dhe testet PostgreSQL nuk janë ekzekutuar në mjedisin e krijimit.
