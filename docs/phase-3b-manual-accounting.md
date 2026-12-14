# Faza 3B.1 — Ditari manual, kapitali dhe shpenzimet

Kërkon Fazën 3A të instaluar dhe të testuar. Nuk krijon tabela ose migrime të reja; përdor `erp.accounts`, `erp.journals`, `erp.journal_lines` dhe `erp.periods`. Përditësimi nuk prek konfigurimin e lidhjes, paketat .NET, përdoruesit, testet ekzistuese ose të dhënat demo.

## API dhe integriteti

- `POST /api/accounting/manual`: `requestId` (UUID), `date`, `description`, `lines` (2–6 rreshta me `code`, `debit`, `credit`). Njëra anë duhet të jetë pozitive dhe tjetra zero, jo më shumë se dy shifra dhjetore; llogaritë nuk përsëriten dhe totalet përputhen. Lejohen vetëm llogaritë 1000, 1010, 3000, 5100, 5200, 5300. Llogaritë e kontrollit të inventarit, TVSH-së, klientëve dhe furnitorëve nuk përdoren manualisht.
- `POST /api/accounting/manual/{id}/reverse`: `date`. Vetëm një kundërregjistrim për ditar manual origjinal; rreshtat debit/kredit ndërrohen, origjinali mbetet i paprekur. Data nuk mund të jetë para origjinalit.
- Autorizimi Admin/Kontabilist dhe antiforgery ekzistuese; transaksione serializable; kufizime dhe trigger-at ekzistues garantojnë balancimin dhe pandryshueshmërinë. Postimi dhe kundërregjistrimi refuzohen në periudha të mbyllura.
- `Source` unik identifikon kërkesën (`manual:<uuid>`) ose kundërregjistrimin (`manual-reversal:<id>`). Riprovimi me të njëjtin UUID dhe përmbajtje kthen ID-në ekzistuese. Mos rifreskoni formularin ose hapni një formular të ri pas një gabimi të paqartë të lidhjes pa kontrolluar më parë ditarin; UUID-ja ruhet vetëm gjatë jetës së formularit.
- Nuk është sistem bankar dhe nuk kontrollon fondet reale të bankës. Postimet lejohen edhe në data që nuk mbulohen nga periudha të krijuara, si në versionin ekzistues.

## Testi demonstrues (në mini_erp_demo)

Me skenarin e mëparshëm (420 debit/kredit, 10 bankë, 110 klientë, 70 furnitorë, fitim bruto 50):
1. Kontabiliteti → Ditari manual → Investim kapitali; data 14.12.2026, 200 EUR debit 1010 dhe 200 EUR kredit 3000. Posto vetëm një herë.
2. Shpenzim operativ; 25 EUR debit 5100 dhe 25 EUR kredit 1010. Posto vetëm një herë.
3. Bilanci provues: 645 EUR debit, 645 EUR kredit, diferenca zero; saldo bankare 185 EUR, kapital 200 EUR kredit, qira 25 EUR debit. Fitim bruto 50 EUR, fitim pas qirasë 25 EUR (pa tatime dhe shpenzime të tjera). Aktiv 295 EUR = detyrime 70 + kapital/fitim 225 EUR.
4. Për provë opsionale, kundërregjistro vetëm ditarin e qirasë: totali i lëvizjeve bëhet 670 EUR në të dyja anët, banka 210 EUR, saldo qiraje zero. Mos fshi origjinalin.

## Instalimet e reja dhe UTF-8

`Database/erp.sql` përdor sintaksë Unicode escape ASCII për gjashtë emrat fillestarë me karaktere jo-ASCII. Mos e ekzekuto përsëri skriptin fillestar në databazë ekzistuese. Për importet e ardhshme me psql, cakto `PGCLIENTENCODING=UTF8` në ambient. Në databazën demo katër emra janë korrigjuar tashmë; kontrollo 5200 dhe 5300 veçmas dhe korrigjo vetëm nëse janë dëmtuar.

## Verifikimi

Ekzekuto `dotnet test MiniERP.sln` me `MINIERP_TEST_DATABASE_CONNECTION` vetëm te databaza lokale `mini_erp_tests`, e cila pastrohet nga fixture. Priten 43 teste me integrimet aktive. Testet e reja mbulojnë kapitalin, shpenzimet, riprovimet, kundërregjistrimin, refuzimin e regjistrimeve të pabalancuara, llogaritë e mbrojtura, autorizimin dhe periudhën e mbyllur. Pastaj `cd frontend`, `npm run build`, `npm run lint`. Verifiko praktikisht skenarin e mësipërm. Testet nuk janë ekzekutuar në ambientin e përgatitjes së këtij patch-i.

Përpara instalimit ndal serverët dhe ruaj backup të kodit. Rikthimi i skedarëve nuk zhbën postimet e reja të ruajtura në databazë. Ato korrigjohen me kundërregjistrime; për rikthim të plotë përdor backup të databazës. Mos përdor të dhënat e prodhimit për prova.

## Jashtë kësaj nënfaze

Krijimi/mbyllja e periudhave nga UI (duhet koordinim me postimet konkurruese), kartela e llogarisë, eksportimi CSV, raportet financiare, TVSH-ja dhe rregullimi i paralajmërimeve të TestServer-it. Nuk ka migrim për këto veçori në këtë paketë.
