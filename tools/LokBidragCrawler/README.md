# LokBidragCrawler

Verktyg som samlar in information om lokalt aktivitetsstöd (LOK-stöd / aktivitetsbidrag) från Sveriges alla kommuner. Resultatet används som underlag när `src/Skojjt.Web/wwwroot/data/aktivitetsbidrag.json` uppdateras.

## Hur det fungerar

1. Hämtar kommunlistan från SKR (https://skr.se/kommunerochregioner/kommunerlista.8288.html).
2. Söker igenom varje kommuns webbplats efter sidor och PDF-dokument om aktivitetsbidrag/LOK-stöd. Sökningen fortsätter tills minst en sida med belopp (kronor per deltagare, sammankomst eller ledare) har hittats, eftersom många kommuner har reglerna på en sida och beloppen i ett separat dokument. Hittas ingen sida med belopp via länkarna efter halva sidbudgeten provas webbplatsens sitemaps (från `robots.txt` och `/sitemap.xml`, även komprimerade `.xml.gz` och textformat) med två tredjedelar av budgeten som extra sidor.
3. Sammanfattar (valfritt) informationen med AI till strukturerad markdown på svenska: belopp, åldersgränser, ledarkrav, sammankomstlängd, rapporteringssystem m.m.
4. Skriver resultatet till:
   - `docs/lok-bidrag/lok-bidrag.md` — sammanställning för alla kommuner.
   - `docs/lok-bidrag/kommuner/*.md` — en fil per kommun med källhänvisningar.

Redan hämtade kommuner hoppas över vid nästa körning om inte `--force` anges. Kommuner där ingen sida hittades eller hämtningen misslyckades söks alltid igen.

AI-svaren cachas i `docs/lok-bidrag/.ai-cache/` (ignoreras av git), med modellen och prompten som nyckel. Är en kommuns text oförändrad vid `--force` eller `--catalog-only` återanvänds svaret i stället för att AI:n frågas igen. När prompten, modellen eller kommunens sidor ändras frågas AI:n på nytt. Antalet anrop och cacheträffar skrivs ut sist i körningen.

## Användning

Standardsökvägarna utgår från repots rot, så verktyget kan startas både därifrån och från Visual Studio. Relativa sökvägar i flaggorna tolkas mot aktuell katalog.

```pwsh
dotnet run --project tools/LokBidragCrawler -- [flaggor]
```

| Flagga | Beskrivning |
|---|---|
| `--out <katalog>` | Utdatakatalog (standard `docs/lok-bidrag`). |
| `--only <namn,namn>` | Kör bara angivna kommuner, t.ex. `--only Jönköping,Göteborg`. |
| `--force` | Hämta om kommuner som redan har en resultatfil. |
| `--missing` | Kör bara kommuner som saknar post i katalogen, och hämta om dem även om de har en resultatfil. Ger 150 sidor per kommun i stället för 60. |
| `--scout` | Kör bara kommuner med minst en scoutkår enligt [Hitta scoutkår](https://www.scouterna.se/hitta-scoutkar/), flest kårer först. |
| `--without-amounts` | Lägg till en katalogpost med bara reglerna (åldrar, minsta antal deltagare, minsta längd) för en kommun utan post när inga belopp hittas. Visas som "Belopp saknas" på sidan Kommunbidrag. |
| `--max-pages <n>` | Antal sidor per kommun innan sitemap provas (standard 60, med `--missing` 150). |
| `--parallel <n>` | Antal kommuner som hämtas parallellt (standard 24). Varje kommuns webbplats får ändå bara en förfrågan i taget. |
| `--ai-parallel <n>` | Antal samtidiga AI-anrop (standard 8). |
| `--no-cache` | Fråga AI:n på nytt även när ett cachat svar finns. |
| `--skip-catalog` | Hoppa över sista steget som uppdaterar `aktivitetsbidrag.json`. |
| `--catalog-only` | Kör bara sista steget (från befintlig `lok-bidrag.md`), ingen crawling. |
| `--catalog <fil>` | Sökväg till katalogen. Standard `src/Skojjt.Web/wwwroot/data/aktivitetsbidrag.json`. |

## AI-sammanfattning (valfritt)

Utan AI-konfiguration skrivs endast hittade sidor och textutdrag. AI väljs via miljövariabler; Ollama har företräde om `OLLAMA_MODEL` är satt.

### Lokalt via Ollama

| Variabel | Beskrivning |
|---|---|
| `OLLAMA_MODEL` | Modell, t.ex. `gemma4` eller `qwen2.5-coder`. |
| `OLLAMA_HOST` | Standard `http://localhost:11434`. |

```pwsh
$env:OLLAMA_MODEL = "gemma4"
dotnet run --project tools/LokBidragCrawler -- --only Jönköping --force
```

Ollama kör som standard ett anrop i taget och köar resten. Sätt miljövariabeln `OLLAMA_NUM_PARALLEL` (t.ex. `4`) och starta om Ollama för att `--ai-parallel` ska få effekt. Välj helst en modell som ryms helt i GPU-minnet; annars körs delar av den på CPU och parallella anrop ger ingen vinst. Om modellen inte är installerad (se `ollama list`) avbryts körningen innan några filer ändras.

### OpenAI-kompatibelt API

| Variabel | Beskrivning |
|---|---|
| `AI_API_KEY` / `OPENAI_API_KEY` | API-nyckel. |
| `AI_ENDPOINT` | Standard `https://api.openai.com/v1/chat/completions`. För GitHub Models: `https://models.github.ai/inference/chat/completions`. |
| `AI_MODEL` | Standard `gpt-4o-mini`. |

### Övrigt

| Variabel | Beskrivning |
|---|---|
| `LOK_VERBOSE=1` | Skriver ut varje besökt sida. |

## Att uppdatera aktivitetsbidrag.json

Som sista steg läser verktyget `lok-bidrag.md` och låter AI:n extrahera strukturerade värden per kommun (kräver AI-konfiguration). Kommunkod hämtas från `MunicipalityCodes`. Regler:

- Finns redan en post för samma kommunkod och år fylls endast saknade fält (eller fält med värdet 0) i – befintliga värden skrivs aldrig över. Har posten redan något belopp läggs inga fler belopp till.
- Saknar en ny post uppgift om ålder, minsta antal deltagare eller minsta längd används 7–25 år, 3 deltagare och 45 minuter. Det noteras i anmärkningen.
- Annars läggs en ny post till med en anmärkning om att den är automatiskt insamlad.
- Kommuner utan belopp, utan hittad sida eller med fel hoppas över. Med `--without-amounts` får en kommun som saknar post ändå en post om underlaget anger minsta antal deltagare eller minsta längd; anmärkningen säger då att beloppen saknas.
- `kalla` sätts till den källa med högst poäng (webbsida eller PDF med `#page=N`). Den fylls också i på befintliga poster för kommunen som saknar källa. Skojjt visar den som länken "Läs kommunens regler" i /dak-analys.
- Årliga eller fasta belopp per förening (t.ex. "fast aktivitetsbidrag 3 000 kr", grundbidrag) tas inte med i beloppsfälten, bara i anmärkningen. Belopp över 500 kr per sammankomst eller 200 kr per deltagare/ledare tas bort med en varning. Befintliga poster med sådana belopp ändras inte men ger en varning.
- Ett belopp per sammankomst upprepas aldrig som belopp per deltagare (t.ex. Piteå: 28 kr per sammankomst + 5 kr per deltagare). `aldersBelopp` med samma belopp för alla åldrar görs om till `beloppPerFlicka`/`beloppPerPojke`, eftersom `aldersBelopp` annars ersätter dem i beräkningen.
- Belopp per medlem (grundbidrag, t.ex. Hofors 30 kr per medlem 7–25 år) är inte aktivitetsbidrag. Nämns ett belopp per deltagare i underlaget bara som ett belopp per medlem tas det bort. Kommuner som då saknar belopp per sammankomst eller deltagare hoppas över.
- Om underlaget bara anger ett belopp per deltagare som "N kr/sammankomst", "N kr per gruppaktivitet" eller liknande, flyttas det till per sammankomst. Fagersta har t.ex. 75 kr per sammankomst. Åldersberoende belopp per sammankomst hamnar i `aldersBeloppPerSammankomst`. Upplands Väsby ger t.ex. 68 kr för 7–13 år och 85 kr för 14–20 år, efter åldern hos flertalet deltagare. Befintliga poster med sådana belopp per deltagare ger en varning.

```pwsh
dotnet run --project tools/LokBidragCrawler -- --catalog-only
```

Leta igen efter kommuner som saknas i katalogen och har en scoutkår:

```pwsh
dotnet run --project tools/LokBidragCrawler -- --missing --scout --without-amounts
```

Resultatet är AI-genererat och kan innehålla fel. Verifiera alltid belopp och regler mot kommunens egen webbplats (källänkar finns i varje kommunfil) innan `src/Skojjt.Web/wwwroot/data/aktivitetsbidrag.json` uppdateras via pull request.
