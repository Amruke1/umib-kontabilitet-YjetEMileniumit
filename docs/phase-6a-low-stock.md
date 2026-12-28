# Faza 6A — Stoku minimal dhe sinjalizimet

Baza: `d6f3420`. Faza shton një prag të konfigurueshëm për çdo produkt. Nuk ndryshon stokun fizik, koston, rezervimet apo regjistrimet kontabël.

## Rregulli

- Stoku i lirë = stoku fizik − sasia e rezervuar.
- Sinjalizo produkt aktiv kur stoku i lirë është më i vogël ose i barabartë me minimumin.
- Minimumi fillestar është 0: produkti sinjalizohet kur nuk ka stok të lirë.
- Produktet joaktive nuk sinjalizohen. Sinjalet llogariten në API, jo nga shumat në frontend.
- Vetëm administratori ndryshon pragun. Rolet me qasje në katalog shohin pragun dhe sinjalizimin; kufizimet ekzistuese për çmimet dhe kostot mbeten.
- Klientët e vjetër që nuk dërgojnë fushën minimumStock e ruajnë pragun ekzistues gjatë ndryshimit të produktit.

## Migrimi

Migrimi AuthDbContext `20261229120000_AddMinimumStock` shton kolonën në skemën erp dhe në skemat e bizneseve ekzistuese. Skripti erp.sql është përditësuar për bizneset e reja dhe instalimet e reja. Minimumi fillestar nuk ndryshon të dhënat historike. Para migrimit të databazës me të dhëna reale, bëni backup dhe verifikoni rikthimin. Mos ekzekutoni erp.sql mbi një skemë që ekziston tashmë. Në instalim me Database__InitializeSchema=true, migrimi zbatohet në nisje.

## Testet

MinimumStockTests kontrollon vlerën fillestare, ruajtjen gjatë migrimit, editimet nga klientët e vjetër, kufijtë numerikë, rezervimet, anulimin, postimin, lejet dhe izolimin e bizneseve.

```powershell
dotnet test MiniERP.sln
cd frontend
npm run build
npm run lint
npm test
```

Testet duhet të përdorin vetëm databazën lokale të dedikuar mini_erp_tests. Për verifikim vizual, përdorni databazën mini_erp_review: krijoni një produkt me minimum 2, postoni blerje 5 njësi, rezervoni 3, kontrolloni sinjalin, anuloni porosinë dhe kontrolloni që sinjali zhduket. Produkti joaktiv nuk sinjalizohet.
