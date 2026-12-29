# Aktivizimi i një biznesi

## Modeli i kësaj faze

Mini ERP mbështet disa biznese të izoluara brenda një instalimi, me skema PostgreSQL të veçanta për bizneset e reja. Regjistrimi publik krijon biznesin dhe administratorin e tij në një transaksion. Për një instalim të dedikuar me kod privat ndiqni hapat e mëposhtëm; për regjistrim publik ndiqni seksionin e fundit.

## Përgatitja nga ekipi

1. Krijoni databazën e klientit dhe konfiguroni `ConnectionStrings__DefaultConnection` privatisht.
2. Përgatitni `public.customers` me `Database/customers.sql`. Aplikoni një herë `Database/erp.sql`, pastaj `Database/erp-stock-workflow.sql`. Mos i ekzekutoni përsëri skriptet fillestare mbi struktura ekzistuese.
3. Me `Database__InitializeSchema=true`, nisja aplikon migrimet e llogarive dhe të profilit të biznesit. Migrimi i bizneseve të ndara i lidh përdoruesit dhe profilin ekzistues me biznesin fillestar. Tabelat e tij të punës mbeten në skemat `public` dhe `erp`.
4. Konfiguroni `Auth__BootstrapToken` me të paktën 32 karaktere të rastësishme. Dorëzojeni privatisht vetëm te pronari që do të krijojë administratorin.
5. Kontrolloni `/health/ready`, HTTPS, kopjet rezervë dhe rikthimin e tyre para dorëzimit.

## Hapat e klientit

1. Hap adresën e instalimit. Pa përdorues ekzistues, shfaqet krijimi i administratorit të parë me kodin privat.
2. Krijon llogarinë dhe hyn automatikisht. Në instalimet e klientëve, regjistrimi publik çaktivizohet me `Auth__AllowTesterRegistration=false`; administratori krijon stafin.
3. Administratori e konfiguron biznesin vetëm herën e parë, në tre hapa. Vendos emrin dhe numrin opsional të regjistrimit, shton kontaktet dhe adresën, pastaj kontrollon të dhënat dhe valutën EUR. Zgjedh **Përfundo konfigurimin**.
4. Nga ikona e profilit lart djathtas, administratori hap **Shto staf**. Secili anëtar merr llogari individuale dhe një rol: Administrator, Shitës, Magazinier ose Kontabilist.
5. Shton furnitorët, produktet dhe klientët. Produktet fillojnë me stok zero; blerjet e postuara krijojnë stokun.
6. Te **Profili im**, secili mund të ndryshojë emrin dhe fjalëkalimin ose të zgjedhë **Dil**. Administratori mund të ndryshojë edhe të dhënat e biznesit aty. Biznesi nuk ka më modul të veçantë në menunë anësore.

## Testimi

Demonstrimi publik është hequr. `?demo=1` nuk jep qasje pa hyrje dhe nuk krijon regjistrime në memorien e shfletuesit. Llogaria ekzistuese `demo-shites` mbahet për prova manuale në instalimin e testimit. Ajo ka lejet e shitësit dhe nuk mund të menaxhojë stafin ose profilin e biznesit. Provat e administratorit bëhen në databazën e veçantë të testeve automatike.

Instalimi i klientit fillon pa të dhëna provuese. Mos përdorni instalimin e testimit si databazë të një klienti real.

## Kufijtë që mbeten

Pagesat kontabël dhe raportet financiare janë të implementuara. Raporti i TVSH-së dhe faturat PDF janë demonstrative; faturimi fiskal i certifikuar dhe dorëzimi automatik i deklaratave tatimore nuk janë pjesë e projektit.

## Regjistrimi publik i bizneseve

Me `Auth__AllowTesterRegistration=true`, butoni **Krijo llogari** krijon një biznes të veçantë dhe e identifikon regjistruesin si Administrator të atij biznesi. Biznesi nis me klientë, produkte, furnitorë, dokumente dhe regjistrime financiare bosh. Plani fillestar kontabël i ka saldot zero. Llogaritë e krijuara nga **Shto staf** marrin rolin e zgjedhur dhe i përkasin biznesit të administratorit.

Çdo biznes i ri përdor një skemë PostgreSQL `workspace_<id>`. Kur shtohet një migrim për tabelat ERP, aplikojeni edhe në skemat e bizneseve të krijuara më parë. Mbani `Auth__AllowTesterRegistration=false` në instalimet ku pronari i vetëm regjistrohet me kodin privat.

Pas regjistrimit të biznesit të parë, përdorni versione që e zbatojnë ndarjen e bizneseve edhe kur riktheni një publikim në Render. Versionet para këtij migrimi përdorin databazën si një biznes të vetëm.
