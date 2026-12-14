# Auditimi i kodit dhe roadmap

Baza: ZIP nga commit `6872d9c6baecc5ec431efb20d0390bb1e780652a`. Auditimi është statik, jo testim i aplikacionit live.

| Fusha | Evidenca në kodin fillestar | Hapi |
|---|---|---|
| Autentikimi / rolet | AuthController, UsersController, AppRoles, RoleTests | Ruaj dhe verifiko në CI |
| Klientët / furnitorët / produktet | Controllers, katalogu, CRUD | Ruaj |
| Blerjet / shitjet | InventoryWorkflow: draft, rezervim, konfirmim, postim, anulim | Ruaj |
| Inventari | StockMovement, kosto mesatare, transaksion serializable | Ruaj dhe testim |
| Kontabiliteti | CreateJournal, tabela accounts/journals, triggers | Plotëso API dhe ndërfaqen e kontabilitetit |
| Pagesat | Tabela payments ekziston; mungon controller/service për pagesa | Faza 2 |
| TVSH | Postimi refuzon VAT jo-zero | Faza 4 |
| Kthimet | Status reversed në skemë; nuk ka veprim kthimi në workflow | Faza 5 |
| Raportet | Nuk ka controller financiar të dedikuar | Faza 3 |
| Rreshtat | LinesJson tekst në documents | Faza 1: migrim dhe model EF në këtë ZIP |

## Renditja e propozuar

1. Normalizimi i rreshtave, provë migrimi dhe CI (kandidat në këtë paketë).
2. Pagesat: arkë/bankë, pagesa të pjesshme, saldot, mbrojtje nga pagesat e dyfishta dhe mbi borxh, kundërregjistrime, autorizimi admin/kontabilist. Ripërdor tabelën payments. Skenari pa TVSH: blerje 100, shitje 150, arkëtim 40, pagesë furnitori 30; AR 110, AP 70, bankë 10, inventar 0, fitim 50.
3. Raportet dhe kontabiliteti: views, bilanci provues, pasqyra e të ardhurave, bilanci, kartela e palëve; shpenzime, kapital, periudha. Pajtimi i nënlibrave me ditarin.
4. TVSH për demonstrim (norma dhe rregulla të verifikuara para implementimit, pa pretendim fiskalizimi).
5. Kthime dhe korrigjime, audit log, numërim fizik; dokumente PDF dhe dashboard real.
6. Testim sigurie, matje të query-ve, backup/restore, dataset demonstrues.
7. ERD i plotë, data dictionary, matricë kriteresh të profesorit, raport akademik dhe prezantim.

Përpara fazës 2: kontrollo skemën reale të databazës së grupit dhe merr kriteret e plota të profesorit. Mos e zgjero projektin në paga, shumë kompani apo magazina. Kjo paketë nuk pretendon implementimin e pagesave ose raporteve.
