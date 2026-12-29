# Mini ERP — Yjet e Mileniumit

Projekt universitar për menaxhimin e një biznesi të vogël që shet pajisje
kompjuterike. Mini ERP lidh klientët, shitjet, magazinën dhe kontabilitetin
në një aplikacion web me role të ndara.

## Funksionalitetet

- Regjistrimi i bizneseve të izoluara, konfigurimi në tre hapa dhe menaxhimi
  i stafit: Administrator, Shitës, Magazinier, Kontabilist.
- Klientët, furnitorët, produktet dhe stoku minimal.
- Blerjet, porositë me disa artikuj, rezervimet, dorëzimet, kthimet,
  kreditnotat dhe dokumentet PDF.
- Pagesat e pjesshme ose të plota, kundërregjistrimet dhe saldot e palëve.
- Ditari me debit/kredit të barabartë, periudhat kontabël, libri kryesor,
  bilanci provues, pasqyrat financiare dhe raporti demonstrues i TVSH-së.
- Numërimi fizik me rregullime të stokut dhe kontabilizim automatik.
- Historiku i aktiviteteve dhe analitika e biznesit me grafikë, rentabilitet
  të produkteve dhe eksport CSV.

## Arkitektura

| Shtresa | Teknologjia |
| --- | --- |
| Ndërfaqja | React, TypeScript, Vite |
| API dhe logjika e biznesit | ASP.NET Core, C# (.NET 10) |
| Databaza | PostgreSQL, Entity Framework Core, Npgsql |
| Testimi | xUnit, PostgreSQL i dedikuar, Node test runner, Oxlint |
| Publikimi | Docker, Render, Neon, GitHub Actions |

Backend-i zbaton autorizimin sipas rolit dhe izolimin e bizneseve. Llogaritë
ruhen në skemën auth; bizneset e reja kanë skemë të veçantë workspace.
Dokumentet e postuara krijojnë regjistrime kontabël dhe lëvizje stoku sipas
rrjedhës së biznesit.

## Nisja lokale

Parakushtet: .NET SDK 10, Node.js 24 dhe PostgreSQL.

1. Përgatit databazën lokale sipas [konfigurimit ERP](docs/erp-setup.md)
   dhe lidhjen private sipas [konfigurimit të databazës](docs/database-setup.md).
   Mos vendos fjalëkalime ose lidhje reale në Git.
2. Nise API-në nga rrënja e repository-t:

   ```powershell
   $env:Database__InitializeSchema = "true"
   $env:Auth__AllowTesterRegistration = "true"
   dotnet run --project backend/MiniERP.Api.csproj --launch-profile http
   ```

3. Në një terminal tjetër:

   ```powershell
   cd frontend
   npm ci
   npm run dev
   ```

4. Hap http://localhost:5173. API-ja lokale dëgjon në portin 5080.

## Verifikimi

Konfiguro MINIERP_TEST_DATABASE_CONNECTION vetëm për databazën e dedikuar
lokale mini_erp_tests. Testet e integrimit pastrojnë skemat e testimit.
Mos përdor databazën e demonstrimit ose atë online.

```powershell
dotnet test MiniERP.sln
cd frontend
npm ci
npm run build
npm run lint
npm test
npm audit --audit-level=high
```

- [Projekti dhe rolet e sistemit](docs/project-description.md)
- [Fushëveprimi aktual](docs/mini-erp-scope.md)
- [Hyrja dhe rolet](docs/roles-and-login.md)
- [Aktivizimi i një biznesi](docs/client-onboarding.md)
- [Publikimi online](docs/online-deployment.md)
- [Kontrolli përfundimtar dhe skenari i demonstrimit](docs/phase-9-release-readiness.md)

Mini ERP është projekt akademik. Raporti i TVSH-së dhe dokumentet PDF
nuk përbëjnë sistem të certifikuar fiskal; historiku i aktiviteteve nuk është
audit ligjor i garantuar.
