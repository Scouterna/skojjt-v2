using MudBlazor;

namespace Skojjt.Web.Theme;

/// <summary>
/// MudBlazor-temat för Skojjt, enligt Scouternas grafiska profil 2026 och samma tema som Scoutnet 2.
/// Färgerna är Scouternas designtokens (wwwroot/css/scouterna-tokens.css). Ändra hellre här än att
/// skriva färgkoder i komponenterna. Instruktion: docs/scouterna-tema.md.
/// </summary>
public static class SkojjtTheme
{
    // Profilfärger (tokens --color-brand-*).
    public const string Scoutbla = "#003946"; // blue-900, text och toppraden
    public const string Hav = "#1B7386"; // blue-600, länkar och fokus
    public const string Himmel = "#A9CCD5"; // blue-300, aktivt menyval
    public const string Dis = "#F2EEE6"; // neutral-50, sidans bakgrund
    public const string Sno = "#FFFFFF"; // ytor
    public const string Gul = "#F9C04E"; // yellow-300, accent

    // Mörkt läge: Scouternas tokens har bara ett ljust tema, så det mörka är härlett ur samma skalor
    // (samma värden som Scoutnet 2).
    private const string DarkBg = "#0F2B32"; // blue-950
    private const string DarkSurface = "#15363E";
    private const string DarkSubtle = "#12323A";
    private const string DarkBorder = "#284951";

    public static MudTheme Theme => new()
    {
        PaletteLight = new PaletteLight
        {
            // Knappar och viktiga ytor i Scoutblå (tonen "default" i scout-button).
            Primary = Scoutbla,
            PrimaryContrastText = Sno,
            PrimaryLighten = "#004958", // blue-800 (hover)
            PrimaryDarken = DarkBg, // blue-950 (nedtryckt)

            Secondary = Hav,
            SecondaryContrastText = Sno,

            Tertiary = "#227649", // green-700
            TertiaryContrastText = Sno,

            Info = Hav,
            InfoContrastText = Sno,
            Success = "#227649", // feedback-success-solid
            SuccessContrastText = Sno,
            // Mörkare gul än profilens Gul, så att texten går att läsa mot ljus bakgrund.
            Warning = "#9D7100", // yellow-600
            WarningContrastText = Sno,
            Error = "#D42F45", // feedback-error-solid
            ErrorContrastText = Sno,

            Dark = Scoutbla,
            DarkContrastText = Sno,

            // Dis är sidans bakgrund, Snö ytor.
            Background = Dis,
            BackgroundGray = "#EBE7DF", // bg-subtle
            Surface = Sno,

            // Scoutblå används i stället för svart.
            TextPrimary = Scoutbla,
            TextSecondary = "#535656", // neutral-700
            TextDisabled = "#A3A19C", // neutral-400

            ActionDefault = "#535656",
            ActionDisabled = "#A3A19C",
            ActionDisabledBackground = "#DEDAD3", // action-disabled-solid

            AppbarBackground = Scoutbla,
            AppbarText = Sno,

            DrawerBackground = Sno,
            DrawerText = Scoutbla,
            DrawerIcon = "#535656",

            Divider = "#DEDAD3", // border-subtle
            DividerLight = "#EBE7DF",

            TableLines = "#DEDAD3",
            TableStriped = "#F7F5F0",
            TableHover = "#F2F6F7", // blue-50

            // Ledarrader och fältens kanter.
            LinesDefault = "#CCE1E6", // blue-200
            LinesInputs = "#878580", // border-input
        },

        PaletteDark = new PaletteDark
        {
            Primary = Himmel,
            PrimaryContrastText = Scoutbla,
            PrimaryLighten = "#CCE1E6", // blue-200
            PrimaryDarken = "#6EA9B8", // blue-400

            Secondary = "#6EA9B8",
            SecondaryContrastText = DarkBg,

            Tertiary = "#519F70", // green-500
            TertiaryContrastText = DarkBg,

            Info = "#6EA9B8",
            InfoContrastText = DarkBg,
            Success = "#519F70",
            SuccessContrastText = DarkBg,
            Warning = Gul,
            WarningContrastText = Scoutbla,
            Error = "#F07A7D", // red-400
            ErrorContrastText = DarkBg,

            Dark = Dis,
            DarkContrastText = DarkBg,

            Background = DarkBg,
            BackgroundGray = DarkSubtle,
            Surface = DarkSurface,

            TextPrimary = Dis,
            TextSecondary = "#C8C5BF", // neutral-300
            TextDisabled = "#6B6B67", // neutral-600

            ActionDefault = "#C8C5BF",
            ActionDisabled = "#6B6B67",
            ActionDisabledBackground = DarkBorder,

            // Toppraden är Scoutblå i båda lägena, som i Scoutnet 2.
            AppbarBackground = Scoutbla,
            AppbarText = Dis,

            DrawerBackground = DarkSurface,
            DrawerText = Dis,
            DrawerIcon = "#C8C5BF",

            Divider = DarkBorder,
            DividerLight = "#1B424B",

            TableLines = DarkBorder,
            TableStriped = DarkSubtle,
            TableHover = "#1B424B",

            LinesDefault = "#004958", // blue-800
            LinesInputs = "#36585F",
        },

        // Inter för text och Season Mix (vikt 600) för sidrubriker, från cdn.scouterna.net (App.razor).
        // Mindre rubriker i Inter fet, som tokens för title-nivån, så att täta vyer förblir lugna.
        Typography = new Typography
        {
            Default = new DefaultTypography
            {
                FontFamily = ["Inter", "system-ui", "sans-serif"],
                LetterSpacing = "normal",
            },
            H1 = new H1Typography { FontFamily = ["Season Mix", "Inter", "sans-serif"], FontWeight = "600", LetterSpacing = "normal" },
            H2 = new H2Typography { FontFamily = ["Season Mix", "Inter", "sans-serif"], FontWeight = "600", LetterSpacing = "normal" },
            H3 = new H3Typography { FontFamily = ["Season Mix", "Inter", "sans-serif"], FontWeight = "600", LetterSpacing = "normal" },
            H4 = new H4Typography { FontFamily = ["Season Mix", "Inter", "sans-serif"], FontWeight = "600", LetterSpacing = "normal" },
            H5 = new H5Typography { FontWeight = "700", LetterSpacing = "normal" },
            H6 = new H6Typography { FontWeight = "700", LetterSpacing = "normal" },
            Subtitle1 = new Subtitle1Typography { FontWeight = "600" },
            Button = new ButtonTypography
            {
                FontWeight = "500",
                TextTransform = "none",
                LetterSpacing = "normal",
            },
        },

        // Knappar och fält har radien 4 px (radius-md). Kort får 8 px i scouterna-mud.css.
        LayoutProperties = new LayoutProperties
        {
            DefaultBorderRadius = "4px",
            DrawerWidthLeft = "260px",
            DrawerWidthRight = "260px",
        },
    };
}
