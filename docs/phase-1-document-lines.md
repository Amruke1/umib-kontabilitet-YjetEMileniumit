# Faza 1 – Normalizimi i dokumenteve

## Problemi dhe zgjidhja

Më parë, `erp.documents.LinesJson` mbante një varg të serializuar me emrin, SKU-në, sasinë, çmimin dhe shumën e produkteve. Lidhja me `erp.products` nuk zbatohej nga një foreign key për secilin rresht. Tani `erp.document_lines` është burimi i vetëm për rreshtat. API-ja vazhdon të kthejë të njëjtën strukturë JSON për frontend-in; nuk është ndryshuar kontrata HTTP.

```mermaid
erDiagram
    DOCUMENTS ||--|{ DOCUMENT_LINES : contains
    PRODUCTS ||--o{ DOCUMENT_LINES : references
    DOCUMENTS {
        int Id PK
        text Kind
        text Status
        decimal Total
    }
    DOCUMENT_LINES {
        int DocumentId PK,FK
        int LineNumber PK
        int ProductId FK
        string Sku
        string Name
        decimal Quantity
        decimal UnitPrice
        decimal Amount
    }
    PRODUCTS {
        int Id PK
        string Sku UK
        string Name
        decimal SalePrice
    }
```

Çelësi primar kompozit (`DocumentId`, `LineNumber`) ruan rendin. Kufizimi unik (`DocumentId`, `ProductId`) ruan rregullin ekzistues të një produkti për dokument. Indeksi `ProductId` ndihmon analizat. Snapshot-et e emrit dhe SKU-së janë të qëllimshme: ato përshkruajnë produktin në momentin e krijimit, jo gjendjen aktuale të katalogut. `Amount` ruhet dhe kontrollohet ndaj sasisë dhe çmimit, për ruajtjen e historikut financiar. Nuk pretendohet 3NF për çdo snapshot. Rregulli i shumës së dokumentit ruhet nga shërbimi ekzistues; nuk është shtuar constraint ndërmjet tabelave për totalin pas migrimit.

## Procedura e sigurt

1. Krijo branch të ri. Ruaj backup të plotë dhe ndalo proceset që shkruajnë në databazën e provës.
2. Rikthe backup-in në një databazë të izoluar. Mos përdor databazën live.
3. Ekzekuto `psql -X -v ON_ERROR_STOP=1 -f Database/erp-document-lines.sql` kundër databazës së provës, pas dy skripteve ekzistuese. Për instalim të ri përdor të tre skriptet në rend.
4. Migrimi mbyll tabelën e dokumenteve për shkrime gjatë ekzekutimit, kontrollon strukturën e JSON-it, precision-in, FK-të, numrin e rreshtave, TVSH zero dhe totalet. Nëse ndonjë kontroll dështon, i gjithë migrimi anulohet; mos korrigjo të dhëna financiare automatikisht. Në një sesion interaktiv ekzekuto ROLLBACK pas gabimit nëse duhet.
5. Pas verifikimit brenda transaksionit, kolona e vjetër hiqet. Lëvizjet e stokut, pagesat, dokumentet dhe ditari nuk rishkruhen nga migrimi. Kontrollo përsëri saldot dhe numrin e regjistrimeve kundrejt backup-it.
6. Nis backend-in e ri vetëm pas migrimit. `/health/ready` kontrollon praninë e tabelës së re. Mos përdor backend-in e vjetër kundër skemës së re.
7. Ekzekuto testet dhe provën manuale më poshtë para çdo deploy-i.

### Rollback

Nëse migrimi dështon para COMMIT, PostgreSQL anulon ndryshimet e transaksionit. Nëse duhet rikthyer versioni i vjetër pasi migrimi ka përfunduar, ndalo shkrimet dhe rikthe backup-in e marrë para migrimit së bashku me backend-in e vjetër. Ky rikthim nuk përmban transaksionet e kryera pas backup-it; për këtë arsye mos lejo shkrime reale derisa ndryshimi të pranohet. Nuk ofrohet down-migration automatik.

## Testet

`RoleFixture` krijon një dokument legacy me snapshot të ndryshëm nga katalogu dhe verifikon migrimin e tij përpara testeve të API-së. `InventoryTests` kontrollon ruajtjen e rendit dhe snapshot-eve pasi ndryshon produkti. Testet ekzistuese kontrollojnë rezervimet konkurruese, postimet dhe autorizimin.

Në PowerShell, përdor vetëm PostgreSQL lokal me databazë të dedikuar `mini_erp_tests` (testet e pastrojnë):

```powershell
$env:MINIERP_TEST_DATABASE_CONNECTION = 'Host=localhost;Database=mini_erp_tests;Username=YOUR_TEST_USER;Password=YOUR_TEST_PASSWORD'
dotnet test MiniERP.sln --configuration Release
cd frontend
npm ci
npm run build
npm run lint
```

Prova manuale: krijo blerje me dy produkte, rifresko listën, konfirmo dhe posto, krijo shitje, rezervo, konfirmo dhe posto. Kontrollo rreshtat, stokun dhe ditarin. Me magazinierin verifiko që API-ja nuk kthen çmimet. Kontrollo edhe që një dokument historik nuk ndryshon kur çmimi në katalog përditësohet.

**Status:** implementim kandidat; .NET SDK dhe PostgreSQL nuk janë në ambientin e përgatitjes së këtij ZIP-i, prandaj build-i dhe testet e integrimit nuk janë ekzekutuar këtu. Asnjë deploy nuk është kryer.
