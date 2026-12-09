# Blerjet, porositë dhe stoku

Përgatit databazën sipas [udhëzimeve ERP](erp-setup.md). Para se të fillosh, krijo një produkt aktiv, një furnitor aktiv dhe një klient.

1. Te **Blerjet**, kontabilisti ose administratori krijon draftin me furnitorin, datën, afatin dhe rreshtat e produktit. Çdo rresht përmban sasinë dhe koston për njësi.
2. Magazinieri ose administratori kontrollon listën dhe zgjedh **Konfirmo sasitë**. Kontabilisti ose administratori zgjedh **Posto** pas pranimit të mallit. Dalin hyrjet te **Magazina** dhe rritet stoku te **Produktet**.
3. Te **Porositë**, shitësi ose administratori krijon draftin për klientin. Çmimi merret nga katalogu dhe ruhet me dokumentin. **Rezervo stokun** ul sasinë e disponueshme. **Anulo** e liron rezervimin para postimit.
4. Magazinieri ose administratori konfirmon sasitë e porosisë. Kontabilisti ose administratori poston shitjen. Postimi heq sasinë nga stoku fizik dhe nga rezervimi, dhe regjistron daljen në historik.

Magazinieri sheh referencat, produktet dhe sasitë. Te **Produktet**, sasia e disponueshme llogaritet si stok fizik minus rezervime. Shitësi mund të shikojë porositë dhe sasitë e lëvizjeve. Kostot dhe vlerat e lëvizjeve shfaqen për administratorin dhe kontabilistin.

Kur dy kërkesa konkurrojnë për stokun e fundit, PostgreSQL pranon vetëm rezervimin që mund të kryhet. Kërkesa tjetër mund të riprovohet pasi të rifreskohet lista. Përsëritja e të njëjtit veprim nuk dyfishon postimin, lëvizjen apo lirimin e stokut.

Postimi ruan dokumentin, lëvizjet dhe ditarin në të njëjtin transaksion. Blerjet rrisin inventarin dhe detyrimet ndaj furnitorit. Shitjet regjistrojnë të ardhurat, llogarinë e klientit dhe koston e mallit sipas mesatares së ponderuar. Periudhat e shënuara si të mbyllura bllokojnë postimin. Kjo rrjedhë universitare përdor dokumente pa TVSH dhe konfirmim të plotë të sasive. Pagesat, kthimet, menaxhimi i periudhave nga faqja dhe raportet mbeten për fazën tjetër.
