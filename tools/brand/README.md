# Skojjts logotyp och ikoner

`build_brand.py` bygger Skojjts logotyp, favicons och appikoner ur samma former, så att de alltid hör ihop.
Logotypen är ordet **skojjt** i Nunito Black där o:et är en prick med en bock, som en markerad närvaro.

| Läge | Bokstäver | Prick | Bock |
|---|---|---|---|
| Ljust | Scoutblå `#003946` | Scoutblå | Gul `#F9C04E` |
| Mörkt | Dis `#F2EEE6` | Gul | urstansad (bakgrunden syns) |

Färgerna kommer från Scouternas grafiska profil 2026, samma som i `src/Skojjt.Web/Theme/SkojjtTheme.cs`.

## Bygga

Kräver Python 3.10 eller senare.

```sh
cd tools/brand
python -m venv .venv
.venv/Scripts/python -m pip install -r requirements.txt   # Linux/macOS: .venv/bin/python
.venv/Scripts/python build_brand.py
```

Skriptet laddar första gången ner Nunito från Google Fonts till `.cache/` (låst till en version och
kontrollerad med SHA-256). Typsnittet checkas inte in. Bokstäverna sparas som konturer, så webbplatsen
behöver inte typsnittet.

Ange en annan sökväg till webbprojektet som första argument om det behövs. Standard är `../../src/Skojjt.Web`.

## Vad som skapas

Alla sökvägar är relativa till `src/Skojjt.Web`. Filerna skrivs över, så ändra i skriptet och bygg om
i stället för att redigera dem för hand.

| Fil | Användning |
|---|---|
| `Components/Shared/SkojjtLogo.razor` och `.razor.css` | Logotypen på startsidan. Byter färg med temat. |
| `wwwroot/img/logo.svg`, `logo-dark.svg`, `logo.png` | Logotypen som fil, för ljus och mörk bakgrund |
| `wwwroot/favicon.svg` | Favicon som följer webbläsarens ljusa eller mörka läge |
| `wwwroot/favicon.ico`, `favicon.png`, `favicon-16x16.png`, `favicon-32x32.png` | Favicons |
| `wwwroot/apple-touch-icon.png` | Ikon på hemskärmen i iOS (180 px, Dis bakgrund) |
| `wwwroot/img/icon-192x192.png`, `icon-512x512.png` | Appikoner i `manifest.json`. 512 används också när länkar delas (`og:image`). |
| `wwwroot/img/android-chrome-144x144.png` | Appikon i `manifest.json`, genomskinlig |
| `wwwroot/img/mstile-150x150.png` | Windows-panel i `browserconfig.xml`, genomskinlig |

## Licens

Nunito är licensierat under SIL Open Font License 1.1, som tillåter att glyferna används i en logotyp.
