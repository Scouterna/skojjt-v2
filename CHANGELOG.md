# Changelog

## [2.5.28] - 2026-12-31
* Uppdaterad information för intressemärkes kartan.
* Översatt scoutnet import progress
* Nu kan man söka på hela namnet i person listan, flera ord matchas separat.

## [2.5.26] - 2026-12-26
* Ny uppdatering av LOK-bidrag för alla kommuner med LokBidragCrawler. Se [Kontrollera närvarokort](/dak-analys).
* Ny excel rapport för närvaro, portad från v1.

## [2.5.25] - 2026-12-23
* Ny logo, vänliga pricken: [vänliga pricken](/img/logo.png)

## [2.5.24] - 2026-12-23
* Updaterat LOK-bidrag för alla kommuner med LokBidragCrawler. Se [Kontrollera närvarokort](/dak-analys).
* Updaterat LokBidragCrawler för att ge bättre resultat.
* [Ny sida](/kommunbidrag) med lista över alla kommuners LOK-bidrag, insamlat av LokBidragCrawler (Lokal AI: gemma4).

## [2.5.22] - 2026-12-21
* Efter inloggning kommer man direkt rätt. Är du ledare för en avdelning hamnar du på avdelningens närvarosida, och har du behörighet till en scoutkår hamnar du på kårens avdelningar för aktuell termin. Har du behörighet till flera kårer visas startsidan som tidigare. Loggar du in från en specifik sida kommer du tillbaka till den sidan.

## [2.5.21] - 2026-12-16
* Kårordförande och vice kårordförande har nu samma behörighet som medlemsregistrerare och ser alla avdelningar i kåren. Logga ut och in igen för att få den nya behörigheten. Se [Roller & behörighet](/hjalp/07-roller-behorighet).

## [2.5.20] - 2026-12-14
* Spara i Sensus kan nu skapa sammankomster som saknas i Sensus. Kryssa i "Skapa saknade sammankomster i Sensus" för att möten med närvaro som saknas i Sensus-arrangemanget ska skapas där innan närvaron förs in.

## [2.5.19] - 2026-12-06
* Uppdaterat temat till Scouterna 2026.

## [2.5.18] - 2026-11-29
* Skippa /login sidan för att logga in med scoutid.

## [2.5.17] - 2026-11-27
* Uppdateringar för nya scoutid (json claims)
* Bugfix: Det gick inte att ändra mötestiden.

## [2.5.16] - 2026-10-24
* Samlade in bidragsregler för fler kommuner och år. Skojjt kan nu beräkna förväntat bidrag för fler kommuner än tidigare. Se hjälpsidan [DAK-export och -import](/hjalp/06-dak-export) för mer information.

## [2.5.11] - 2026-09-02
* Namnen på avdelningssidan scrollade med möten vilket gjorde det lite svårt att registrera närvaro med många framtida möten förbokade.
* Ny knapp för att dölja alla framtida möten på avdelningssidan, vilket borde göra det enklare om man lägger in möten i förväg.

## [2.5.10] - 2026-09-02
* Bugfix: Vice avdelningsledare hade inte access till avdelningens närvarokort. Vice avdelningsledare har nu samma behörighet som avdelningsledare.
* Ny tre-punkters meny per person för att ta bort en person från avdelningen mm. Tidigare var man tvungen att använda "visa detaljer" sen ta bort.

## [2.5.8] - 2026-08-19
* Bugfix: Kryssa i en märkesdel för en scout med märkesframsteg importerade från Skojjt v1 gav felet "An error occurred while saving the entity changes." Importerade delresultat saknade koppling till märkets delar, vilket gjorde att de dels inte syntes som ikryssade, dels krockade med en ny rad när ledaren kryssade i samma del. Befintliga rader kopplas nu ihop automatiskt vid uppgradering.

## [2.5.7] - 2026-08-19
* Bugfix: Ledarroll på en avdelning ger ledare på fler avdelningar #24

## [2.5.0] - 2026-08-03
* Karta för intressemärken.
* Skojjt admin användare kan nu läggas till per UIDs (scoutnet id).

## [2.4.0] - 2026-08-03
* Skapa en avdelning som inte finns i Scoutnet. Registeransvariga kan nu skapa lokala avdelningar direkt i Skojjt via panelen **Skapa avdelning** på terminens översikt, till exempel för tillfälliga eller lokala grupper. Avdelningen får ett lokalt ID och kan hanteras precis som en avdelning importerad från Scoutnet.
* Bugfix: Läger kunde visas för fel scoutkår.

## [2.3.2] - 2026-08-03
* Bugfix: Rätt sidtitel i webbläsarflik och sökresultat. Den statiska standardtiteln i `App.razor` renderades tidigare efter sidans egen `PageTitle`, vilket kunde göra att den generiska titeln "Skojjt - Närvarosystem för scouter" användes istället för den sidspecifika.
* Bugfix: När man gör en person till ledare så stannar checkmark kvar i listan men personen flyttar upp.

## [2.3.1] - 2026-07-24
* Förbättrad sökmotorindexering av hjälpsidorna. Varje hjälpsida får nu en egen metabeskrivning (`meta description`), en kanonisk länk (`canonical`) och explicit `robots: index,follow`. Startsidan `/hjalp` visar nu en riktig innehållsförteckning istället för att omdirigera, vilket gör att sökmotorer kan indexera och länka till varje enskild hjälpsida. Länk till hjälpsidorna: https://skojjt.scouterna.net/hjalp/

## [2.3.0] - 2026-07-24
* Import av DAK-filer (Digitalt Aktivitetskort) från andra system. Det innebär att man kan importera möten och närvaro från en DAK-fil till en avdelning och termin i Skojjt. Importen är inkrementell – den lägger till möten som saknas och rör inte befintliga möten om de är identiska. Skiljer sig ett möte får du välja vilken version som gäller.

## [2.2.7] - 2026-07-23
* Lutande text för mötesnamn som i Skojjt v1. Tidigare visades bara datum för möten. En del avdelningar använder mötesnamet för att veta vems som tänte lyktan senast osv.

## [2.2.5] - 2026-07-23
* Bugfix: Importera läger från Scoutnet fungerade inte för Jamboree26, bug med tomma arrayer i JSON.

## [2.2.4] - 2026-07-07
* Bugfix: Undvik fel 431 Request Header Fields Too Large, för användare med många claims.
* Notera senaste import från scoutnet, visa en knapp för import om det är en gammal import.

## [2.2.3] - 2026-04-17
* Bugfix: Lägg till person i avdelning funkar med borttagna personer.
* CSV export från sidan med alla personer är implementerad.

## [2.2.2] - 2026-04-17
* Bugfix: Personer som slutar ska inte tas bort från avdelningen, utan bara markeras som borttagna (B). Det gör att deras närvaro fortfarande syns i avdelningen.

## [2.2.1] - 2026-04-14
* Licens ändrad till MIT.
* Dokumentation uppdaterad.

## [2.2.0] - 2026-04-13
* Importera aktivitet som en avdelning från ett Scoutnet-arrangemang, inte bara deltagare. Det innebär att lägerdagar skapas automatiskt i Skojjt baserat på arrangemangets datumintervall.
* Changelog nu på svenska ;-)

## [2.1.2] - 2026-04-10
* Synka sensus lista, skicka din närvaro direkt till din elista på sensus e-tjanst.

## [2.1.1] - 2026-04-06
* Instruktionsvideo tillagd i dokumentationen.
* Nytt API-endpoint `/api/v1/me` som returnerar information om den inloggade användaren och dess scoutkårer och avdelningar.

## [2.1.0] - 2026-04-05
* Alla medlemsregistrerare kan nu se märkesmallar.
* Fix: bugg där kryssrutan markerades för nästa person i listan när man fyllde i en märkesrad.
* Förbättrad dokumentation för märkesmallar med nytt avsnitt om hur man lägger till märkesbilder.
* Förbättrad layout för dokumentationssidor med bättre mellanrum.
* Fix: datumväljaren kunde ibland starta på söndag — nu startar den alltid på måndag oavsett kulturinställning.
* Fix: märkesbilden i märkeslistan visades inte, nu gör den det.

## [2.0.10] - 2026-04-01
* Fix för parsning av changelog

## [2.0.9] - 2026-04-01
* Fix för avdelningar med negativt ID (skapade i skojjt v1), url fungerade inte pga svenskt minus tecken, vad det nu är bra för.
* PWA-stöd: manifest, service worker och ikoner för installation som app.
* Fäst genvägar till avdelningar på startsidan.

## [2.0.8] - 2026-03-31
* Närvarostatistik och personflödesgrafer tillagda.
* Personflödesprojektion sprider jämnt över avdelningar.

## [2.0.7] - 2026-03-31
* Ny domän: skojjt.scouterna.net. Omdirigering från gamla domännamn.
* Uppgraderat till MudBlazor 9.2.0 med anpassning till breaking changes.
* CONTRIBUTING.md tillagd.
* Omarbetad versionsvisning med AppVersionHelper.

## [2.0.5] - 2026-03-29
* Borttagen legacy User-entitet och stöd för users-tabellen.

## [2.0.4] - 2026-03-29
* Automatisk versionering via MinVer från git-taggar.
* Centraliserad och uppdaterad versionshantering.

## [2.0.3] - 2026-03-29
* Uppdaterad dokumentation: terminstider, patruller, inloggningshjälp, GDPR-referenser.

## [2.0.2] - 2026-03-28
* Inbyggt dokumentationssystem (hjälpsidor i appen).
* Avdelningsbaserad behörighet - användare ser bara avdelningar de har roll i via ScoutID.
* Stöd för troop-baserade roller i ScoutID claims-transformation.
* Utskrivbar Sensus-närvarorapport och exportknapp.
* Registrering på Scoutnets väntelista via API vid tillägg av ny medlem.
* Datumväljaren startar nu alltid på måndag (sv-SE kultur på alla trådar).
* Märkesframsteg visas på personsidan, förbättrad märkes-UX.
* Patrullstöd vid Scoutnet-import.
* Stöd för flerdagarshajker och lägernattsberäkning i närvarosammanställning.
* Klickbara märkesnamn som länkar till märkesdetaljer.
* Admin-UI och API för import av legacy-data från ZIP-fil.
* API-nyckel-autentisering för admin-endpoints.
* Förbättrad Blazor-återanslutning och felhantering.
* Application Insights-integration och användarspårning.
* Uppdaterade beroenden (EF Core, Npgsql m.fl.).

## [2.0.1]
* Användardokumentation tillagd. Se [Hjälp](/hjalp/01-komma-igang) för mer information.

## [2.0.0] - 2026-02-16
* Första releasen av v2. Detta är en omskrivning av skojjt v1.
  Skojjt v1 var skriven i Python som kördes på Google App Engine.
  Det här projektet är i C# med Blazor-sidor. Databasen är Postgres.
  Hosting är på Azure.
  Många begränsningar i v1 är borttagna, t.ex. att en ledare bara kunde föra närvaro i en scoutkår.
  Inloggning sker via ScoutID, du direkt får tillgång till dina scoutkårer där du är ledare.
  Flera av de gamla funktionerna är inte implementerade ännu.
* SAML 2.0-autentisering via ScoutID.
* DAK-analys (Digitalt Aktivitetskort) för exportering till kommun.
* Mörkt läge med beständig inställning.
* Admin-gränssnitt för databasstatus och hantering.
* Scoutkårs- och avdelningshantering med Scoutnet-import.
* Närvarokort med ledare/deltagare-uppdelning och bulk-åtgärder.
* Märkessystem med bildstöd.
* CSV-export av medlemmar.
* Personnummervalidering med kontrollsiffra.
