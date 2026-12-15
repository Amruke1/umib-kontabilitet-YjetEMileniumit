# Aktivizimi i një biznesi

## Modeli i kësaj faze

Një instalim i Mini ERP i përket vetëm një biznesi. Për çdo klient të ri krijohet një databazë dhe shërbim i veçantë, me adresë, connection string dhe çelësa privatë të veçantë. Mos vendosni dy klientë në të njëjtën databazë: ky version nuk zbaton ndarje sipas kompanisë brenda një instalimi.

## Përgatitja nga ekipi

1. Krijoni databazën e klientit dhe konfiguroni `ConnectionStrings__DefaultConnection` privatisht.
2. Përgatitni `public.customers` me `Database/customers.sql`. Aplikoni një herë `Database/erp.sql`, pastaj `Database/erp-stock-workflow.sql`. Mos i ekzekutoni përsëri skriptet fillestare mbi struktura ekzistuese.
3. Me `Database__InitializeSchema=true`, nisja aplikon migrimet e llogarive dhe të profilit të biznesit. Për instalime ekzistuese migrimi i ri shton vetëm `auth.business_profile`; nuk ndryshon llogaritë ose regjistrimet e biznesit.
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

Ky ndryshim shton konfigurimin fillestar dhe heq demonstrimin publik. Nuk shton abonime, pagesa për shërbimin, regjistrim automatik të kompanive, rikuperim fjalëkalimi me email ose ndarje të shumë bizneseve në një instalim. Faturimi fiskal, deklarimet tatimore dhe pagesat kontabël duhen trajtuar sipas fushëveprimit të moduleve; mos i premtoni si të përfunduara.

## Regjistrimi i testuesve

Vetëm instalimi i përbashkët i testimit përdor `Auth__AllowTesterRegistration=true`. Testuesit zgjedhin Krijo llogari, regjistrojnë username dhe fjalëkalimin e tyre dhe hyjnë automatikisht si Shitës. Të gjitha këto llogari punojnë me të dhënat e këtij instalimi të testimit. Asnjë rol nuk merret nga formulari. Regjistrimi nuk lejohet para krijimit të administratorit të parë. Për klientët realë, vendoseni këtë vlerë false dhe përdorni instalime të veçanta.
