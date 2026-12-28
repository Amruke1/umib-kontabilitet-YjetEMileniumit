# Faza 5A — Kronologjia e postimeve

Baza e ndryshimit: `b3f34e0`. Nuk ndryshon skema e databazës, navigimi apo dizajni. Nuk rishkruhen postimet historike.

## Rregullat

- Postimi i blerjes/shitjes ose kreditnotës nuk mund të ketë datë para një lëvizjeje tashmë të postuar për ndonjë produkt në dokument.
- Pagesa, kundërregjistrimi ose kreditnota nuk mund të ketë datë para një pagese, kundërregjistrimi ose kreditnote tashmë të postuar për të njëjtin dokument.
- Lejohen disa postime në të njëjtën datë. Rregulli kontrollon vetëm produktet/dokumentin përkatës; nuk bllokon datat e dokumenteve të palidhura.
- Draftet, rezervimet, konfirmimet, anulimet dhe përsëritjet idempotente nuk ndryshojnë sjelljen ekzistuese. Një refuzim kthen HTTP 409 dhe transaksioni nuk ruan lëvizje ose ditar të ri.
- Kontrollet ekzekutohen brenda transaksioneve Serializable të workflow-ve ekzistuese.

Kufizimi është një vendim i thjeshtuar për një projekt me kosto mesatare lëvizëse: nuk lejohet rillogaritja retrospektive e kostos. Nuk është një motor i përgjithshëm për korrigjimet në periudha të kaluara. Të dhënat e vjetra potencialisht jashtë rendit duhen shqyrtuar veçmas; nuk ndryshohen automatikisht.

## Testet

`PostingChronologyTests` krijon biznese të izoluara: kontrollon postime jashtë rendit, rezervim të pandryshuar pas refuzimit, datë të njëjtë, produkte të palidhura, kreditnota, pagesa, kundërregjistrimet dhe pajtimin financiar sipas datës.

Në databazën lokale të dedikuar `mini_erp_tests`:

```powershell
dotnet test MiniERP.sln --filter FullyQualifiedName~PostingChronologyTests
dotnet test MiniERP.sln
```

Testet nuk duhen ekzekutuar ndaj databazës demo ose online.
