# Faza 3A – Pasqyra kontabël

Kjo fazë shton vetëm operacione leximi mbi skemën ekzistuese PostgreSQL. Nuk kërkon migrime. Nuk ndryshon postimin e blerjeve, shitjeve ose pagesave. Administratorët dhe kontabilistët kanë qasje; magazinierët dhe shitësit jo. Autorizimi zbatohet edhe në API.

## Funksionet

- Plani kontabël: të gjitha llogaritë ekzistuese, përfshirë joaktive dhe pa lëvizje.
- Ditari: vetëm regjistrimet e vulosura (`Sealed`), me interval datash, renditje sipas ID-së dhe faqe nga 50 regjistrime. Rreshtat detajohen me kodin, emrin dhe debit/kredit. ID-ja dhe `Source` identifikojnë postimin; ID-ja nuk është seri fiskale.
- Bilanci provues: kumulativ deri në datën e zgjedhur ose të gjitha postimet kur data nuk jepet. Një query me JOIN, LEFT JOIN, SUM, GROUP BY dhe COALESCE përfshin çdo llogari. Backend-i llogarit totalet me decimal dhe ndan saldot përfundimtare debit/kredit. Filtri tekstual i ndërfaqes nuk ndryshon totalet e raportit.
- Periudhat: lista ekzistuese, vetëm lexim.

API: GET `/api/accounting/trial-balance?asOf=2026-12-14`, `/api/accounting/journals?from=2026-12-01&to=2026-12-31&beforeId=100`, `/api/accounting/journals/{id}`, `/api/accounting/periods`. Të gjitha filtrat e datave dhe cursori janë parametra SQL, jo interpolim i tekstit të SQL-së nga përdoruesi.

## Pranimi

Në databazën demo me vetëm BL-001 (100 EUR), SH-001 (150 EUR), PAG-001 (40 EUR) dhe PAG-002 (30 EUR), presim 4 ditarë, 420 EUR total debit dhe 420 EUR total kredit; saldo debit 220 EUR dhe saldo kredit 220 EUR. Llogaritë: 1010 = 10 debit, 1100 = 110 debit, 1200 = 0, 2000 = 70 kredit, 4000 = 150 kredit, 5000 = 100 debit. Të tjerat zero. Këto janë rezultate të pritshme të UI-së, jo test i ekzekutuar për këtë version.

Dy teste të reja kontrollojnë autorizimin, ditarin, filtrimin, detajet dhe bilancin kumulativ. Ekzekuto `dotnet test MiniERP.sln` me `MINIERP_TEST_DATABASE_CONNECTION` të drejtuar vetëm te `mini_erp_tests` (testet e pastrojnë). Priten 41 teste në total. Pastaj `cd frontend`, `npm run build`, `npm run lint`. Testo në `mini_erp_demo`, jo në databazën origjinale. Nuk është ekzekutuar .NET/PostgreSQL në mjedisin e krijimit të kësaj pakete.

## Kufizimet dhe faza 3B

Krijimi/çaktivizimi i llogarive, ditari manual, shpenzimet operative, kundërregjistrimi manual dhe krijimi/mbyllja e periudhave do të implementohen më pas, me kontroll të konkurrencës me postimet ekzistuese. Bilanci provues nuk është bilanci i gjendjes ose pasqyra e të ardhurave. Nuk shtohet logjikë fiskale. Paralajmërimet e TestServer, renditjes së queries dhe mbrojtjes së çelësave mbeten për rishikim.
