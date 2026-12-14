# Faza 4 – Raportet financiare

Endpoint vetëm për lexim: `GET /api/accounting/reports?from=2026-12-01&to=2026-12-31`. Lejohet vetëm Administrator dhe Accountant. Datat janë përfshirëse; të gjitha llogaritjet përdorin të njëjtën pamje PostgreSQL (Repeatable Read) dhe vetëm ditarët e vulosur. Nuk ka migrim SQL. Raporti shfaqet në Kontabiliteti → Raportet financiare.

- Bilanci i gjendjes: saldot debit-kredit për aktivet, kredit-debit për detyrimet dhe kapitalin deri në `to`. Rezultati kumulativ i llogarive të të ardhurave/shpenzimeve i shtohet kapitalit të regjistruar; mbyllja vjetore nuk është implementuar. Diferenca = aktive − detyrime − ekuitet.
- Pasqyra e të ardhurave: lëvizjet brenda intervalit, të ardhurat minus kostoja 5000 minus shpenzimet e tjera. Marzhet = fitimi përkatës / të ardhurat × 100, ose N/A kur të ardhurat nuk janë pozitive. Fitimi para tatimit (tatimi nuk është implementuar).
- Rrjedha e parasë: ndryshimet neto në 1000/1010 sipas ditarit; kundërllogaritë operative të planit aktual klasifikohen operative, 3000 financuese. Transferet e brendshme netohen. Regjistrimet me kategori të përziera dhe llogaritë pa klasifikim të përcaktuar shfaqen veçmas; nuk ka llogari investuese në planin aktual. Diferenca = saldo fundore − saldo fillestare − rrjedha neto. Nuk pretendohet mbulim i plotë i IAS 7, klasifikim i rrjedhave bruto ose instrumenteve financiare.
- Arkëtimet/detyrimet: dokumentet me ditar të vulosur deri në datën fundore, minus pagesat origjinale plus kundërregjistrimet sipas datës së ditarit. Nuk përdoret statusi aktual i pagesës për raportet historike. Afati i kaluar (dueDate < to) tregon vonesë. Pajtohen me llogaritë 1100/2000. Deri 5000 dokumente të hapura; mbi këtë kufi përgjigje 422, jo prerje e heshtur. Kthimet e dokumenteve nuk mbulohen ende; kërkojnë zgjerim kur të implementohen.
- CSV UTF-8 me presje, kolonat e shumave numerike, mbrojtje e fushave tekstuale nga formula injection sipas fazës 3B2. CSV përmban përmbledhjet, marzhet, llogaritë dhe dokumentet; nuk ruan formatimin Excel.

## Skenari demonstrues 01–31.12.2026

Aktive 295; detyrime 70; kapital i regjistruar 200; rezultat kumulativ 25; ekuitet 225; diferencë 0. Të ardhura 150; kosto 100; fitim bruto 50; qira 25; fitim para tatimit 25; marzh bruto 33.33%; marzh para tatimit 16.67%. Rrjedhë operative −15; financuese +200; investuese 0; neto 185; saldo fundore 185; pa klasifikim 0; diferencë 0. Arkëtime 110, detyrime 70; pajtimi 0 për secilën. Lëvizjet e ditarit 694.98 debit/kredit nuk ndryshojnë kur raportet gjenerohen.

## Testimi

`dotnet test MiniERP.sln` me databazën e dedikuar mini_erp_tests (jo demo). Tri teste të reja: skenari i plotë me pagesa dhe kundërregjistrim në datë tjetër; ditar i përzier; validimi dhe autorizimi. Synimi 49 teste pa skip, nëse 46 testet e fazës së kaluar mbeten të pandryshuara. Në frontend `npm run build`, `npm run lint`, pastaj kontrolli manual i raporteve dhe CSV. Testet e reja nuk janë ekzekutuar në mjedisin e krijimit të paketës; kërkohet verifikim lokal.
