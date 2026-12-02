# Scouternas tema i Skojjt

Skojjt har samma visuella tema som Scoutnet 2: Scouternas grafiska profil 2026 med Scouternas designtokens. Det här dokumentet beskriver hur temat är uppbyggt och hur det används i nya sidor.

## Delarna

| Fil | Innehåll |
|---|---|
| `src/Skojjt.Web/wwwroot/css/scouterna-tokens.css` | Scouternas designtokens (färger, typsnitt, radier, skuggor) från [Scouterna/ui](https://github.com/Scouterna/ui), grenen `feat/new-brand-tokens`. Genererad: ändra inte för hand. Samma fil som `web/src/lib/styles/scouterna-tokens.css` i Scoutnet 2. |
| `src/Skojjt.Web/Theme/SkojjtTheme.cs` | MudBlazors tema: ljus och mörk palett byggda på tokens, typsnitten och radierna. |
| `src/Skojjt.Web/wwwroot/css/scouterna-mud.css` | Det som paletten inte räcker till: knappformerna från `scout-button`, aktivt menyval, kort, toppraden med logotypen, avataren och fokus. |
| `src/Skojjt.Web/wwwroot/img/brand/` | Scouternas logotyp (oförändrad). Se README i katalogen om varumärket. |
| `src/Skojjt.Web/Components/App.razor` | Typsnitten från `cdn.scouterna.net`, stilmallarna och färgerna för mörkt läge innan Blazor har startat. |
| `src/Skojjt.Web/Components/Layout/MainLayout.razor` | Toppraden: logotypen i Dis, ett streck och "Skojjt", och avataren med initialen. |

## Färger

Paletten sätter färgerna, så komponenterna använder `Color.Primary`, `Color.Secondary` och så vidare, inte färgkoder.

| MudBlazor | Ljust läge | Mörkt läge | Används till |
|---|---|---|---|
| `Primary` | Scoutblå `#003946` | Himmel `#A9CCD5` | Fyllda knappar, rubriker, viktiga ytor |
| `Secondary` | Hav `#1B7386` | `#6EA9B8` | Länkar, fokus |
| `Background` | Dis `#F2EEE6` | `#0F2B32` | Sidans bakgrund |
| `Surface` | Snö `#FFFFFF` | `#15363E` | Kort, menyn |
| `TextPrimary` | Scoutblå | Dis | Text (Scoutblå i stället för svart) |
| `Success`, `Warning`, `Error`, `Info` | Tokens `feedback-*` | Ljusare varianter | Status |
| `AppbarBackground` | Scoutblå | Scoutblå | Toppraden är Scoutblå i båda lägena |

Gul (`#F9C04E`) är accentfärgen. Den används till avataren och, i mörkt läge, till varningar. I ljust läge är `Warning` mörkare gul (`#9D7100`), så att texten går att läsa.

Scouternas tokens har bara ett ljust tema. Det mörka är härlett ur samma färgskalor och är detsamma som i Scoutnet 2.

## Typsnitt

- **Inter** för all text, och **Season Mix** (vikt 600) för sidrubriker (`Typo.h1`–`Typo.h4`). Mindre rubriker (`Typo.h5`, `Typo.h6`) är Inter fet, så att täta vyer blir lugna.
- Båda laddas från Scouternas CDN (`https://cdn.scouterna.net/fonts/fonts.css`). Season Mix är licensierat för Scouterna och får inte checkas in. Om CDN:en inte svarar används systemets typsnitt.

## Knappar

Formerna kommer från `scout-button` i Scouterna/ui:

| Knapp | Utseende |
|---|---|
| `Variant.Filled`, `Color.Primary` (handling) | Fylld med avskurna hörn (formen "cut") |
| `Variant.Filled` med `Href` (navigering) | Fylld med pilspets åt höger (formen "arrow") |
| `Variant.Outlined` | Tunn kontur, radien 4 px |
| `Variant.Text` | Utan kontur |

Med tangentbordsfokus blir en fylld knapp en vanlig ruta med fokusram, eftersom formen annars skulle klippa bort ramen.

## Använda temat i en ny sida

1. Använd MudBlazors komponenter och `Color.*`. Skriv inga färgkoder i komponenterna.
2. Sidrubriken är `<MudText Typo="Typo.h4">`, i Season Mix. Rubriker i kort är `Typo.h6`.
3. Behöver en sida en egen färg: använd en token i CSS, till exempel `var(--color-brand-hav)` eller `var(--color-feedback-success-bg)`. Alla namn finns i `scouterna-tokens.css`.
4. Text på en Scoutblå yta är Dis eller Snö, och fokusramen Himmel (`var(--color-border-focus-inverse)`).

## Uppdatera tokens

När Scouterna ger ut nya tokens kopieras `tokens.css` från `@scouterna/design-tokens` (eller `scouterna-tokens.css` från Scoutnet 2) till `wwwroot/css/scouterna-tokens.css`. Ändras profilfärgerna uppdateras också konstanterna i `SkojjtTheme.cs`, eftersom MudBlazors palett behöver färgkoder och inte kan läsa CSS-variabler.

## Samma tema i en annan app

Samma steg fungerar för andra MudBlazor-appar inom Scouterna:

1. Kopiera `scouterna-tokens.css`, `scouterna-mud.css` och logotyperna.
2. Kopiera paletten och typografin från `SkojjtTheme.cs` till appens `MudTheme`.
3. Byt typsnitten i `App.razor` mot `cdn.scouterna.net/fonts/fonts.css` och lägg `scouterna-mud.css` efter MudBlazors och appens stilmallar.
4. Sätt logotypen i Dis i toppraden, ett streck och produktnamnet (klasserna `sn-brand`, `sn-brand-logo` och `sn-brand-product`).
