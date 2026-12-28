# Konfigurimi i moduleve ERP

## Databaza

Përgatit lidhjen PostgreSQL dhe tabelën `public.customers` sipas [konfigurimit të databazës](database-setup.md). Udhëzimet për llogaritë, rolet dhe administratorin fillestar janë te [Hyrja dhe rolet](roles-and-login.md). Katalogu përdor përdoruesit ekzistues të `auth.users`.

Ekzekuto `Database/erp.sql` një herë në databazën e synuar pasi të krijohet `public.customers`. Në pgAdmin përdor **Query Tool** dhe ekzekuto të gjithë skedarin së bashku. Me `psql`, lidhja mund të konfigurohet në ambientin lokal:

```powershell
psql -X -v ON_ERROR_STOP=1 -f Database/erp.sql
```

Skripti hap një transaksion dhe shton skemën `erp` me 9 tabela, 14 llogari kontabël shembull, indekse dhe kufizime. Nëse skema ekziston, kontrollo versionin dhe strukturën para çdo korrigjimi. Për ndryshimet e ardhshme përdor migrime shtesë që ruajnë regjistrimet.

Për blerjet dhe porositë, ekzekuto një herë `Database/erp-stock-workflow.sql` pas `erp.sql`. Ky migrim shton identifikuesin e kërkesës dhe indeksin unik te `erp.documents`. Udhëzimet e përdorimit janë te [Blerjet, porositë dhe stoku](inventory-workflow.md).

Pas migrimit `erp-stock-workflow.sql`, ekzekuto `Database/erp-document-lines.sql` një herë. Ky migrim shton tabelën e dhjetë `erp.document_lines`, verifikon dokumentet historike dhe heq kolonën e vjetër `LinesJson`. Lexo [udhëzimin e migrimit](phase-1-document-lines.md) përpara ekzekutimit.

Për instalime të reja lokale, ekzekuto edhe `Database/erp-final-workflow.sql` pas skriptit të rreshtave. Për instalimet ekzistuese online, migrimi i backend-it aplikon të njëjtën strukturë për çdo biznes.

Në prodhim përgatit backup ose pikë rikthimi, provo skriptet në databazë prove dhe aplikoji para deploy-it të API-së. `/health/ready` verifikon qasjen te klientët, përdoruesit, katalogu dhe struktura e dokumenteve. Faqja dhe API-ja në Render përdorin të njëjtin host HTTPS.

## Produktet dhe furnitorët

| Roli | Produktet | Furnitorët |
| --- | --- | --- |
| Administratori | Shikon dhe menaxhon | Shikon dhe menaxhon |
| Shitësi | Shikon katalogun, sasitë dhe çmimin e shitjes | Pa qasje |
| Magazinieri | Shikon katalogun dhe sasitë | Pa qasje |
| Kontabilisti | Shikon edhe koston dhe vlerën e stokut | Shikon kontaktet |

Administratori shton, ndryshon, çaktivizon dhe riaktivizon regjistrimet. Çaktivizimi i mban të dhënat për historikun. SKU-ja është unike dhe ruhet me shkronja të mëdha. Çmimi i shitjes është pozitiv dhe pranon deri në katër shifra dhjetore. Produktet e reja nisin me zero stok. Blerjet dhe shitjet e postuara krijojnë lëvizjet që shfaqen te Magazina.

## Testimi

```powershell
dotnet test MiniERP.sln
cd frontend
npm run build
npm run lint
```

Testet e integrimit ekzekutohen në GitHub me PostgreSQL të përkohshëm. Për testim lokal vendos `MINIERP_TEST_DATABASE_CONNECTION` për databazën e dedikuar `mini_erp_tests` në `localhost` ose `127.0.0.1`. Testet pastrojnë tabelat e aplikacionit në atë databazë. Ato mbulojnë skemën, hyrjen, rolet, katalogun dhe kufizimet për ditarin e periudhat.

Për provë në faqe, hyr si administrator. Te **Produktet** provo krijimin me SKU unik dhe të njëjtën SKU për herë të dytë. Te **Furnitorët** provo një email të pavlefshëm dhe një të vlefshëm. Pas ruajtjes, rifresko faqen dhe kontrollo regjistrimet. Me rolin Magazinier, kontrollo që tabela e produkteve tregon vetëm të dhënat e katalogut dhe sasitë.

Për backup të plotë në zhvillim, përdor pgAdmin **Backup** me formatin **Custom** dhe provo **Restore** në një databazë tjetër. Backup-i përmban të dhëna biznesi dhe hash-e fjalëkalimesh. Ruaje privatisht.

## Kthimet, draftet dhe TVSH-ja

- Draftet ndryshohen para rezervimit ose konfirmimit. Pas postimit, dokumenti mbetet historik.
- Administratori dhe kontabilisti mund të postojnë kreditnota të plota ose të pjesshme nga dokumenti i postuar. Kreditnota përdor çmimet, sasinë dhe TVSH-në e dokumentit origjinal. Shitjet e kthyera rikthejnë koston origjinale në stok; kthimet te furnitori përdorin vlerësimin mesatar aktual dhe regjistrojnë diferencën e kostos në llogarinë 5300.
- Kreditnota zvogëlon borxhin. Nëse shuma e paguar tejkalon detyrimin e korrigjuar, teprica evidentohet si rimbursim në arkë ose bankë. Sistemi nuk dërgon para.
- Raporti i TVSH-së te Raportet financiare paraqet normat 0%, 8% dhe 18%, TVSH-në e shitjeve dhe blerjeve, kreditnotat dhe pajtimin me llogaritë kontabël për intervalin e zgjedhur. Është raport demonstrues.

### Numërimi fizik (Faza 6B)

Për instalime të reja, ekzekuto edhe `Database/erp-stock-counts.sql` pas `erp-final-workflow.sql`. Për databazat ekzistuese përdor migrimin e backend-it me `Database__InitializeSchema=true`; bëj kopje rezervë dhe verifiko rikthimin para përditësimit të databazës online. Shih `docs/phase-6b-stock-counts.md`.
