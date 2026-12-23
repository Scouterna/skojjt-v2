using System.Globalization;
using System.Text.RegularExpressions;
using Skojjt.Core.Exports.Validation;

namespace Skojjt.Web.Components.Pages;

/// <summary>
/// Texts for showing a municipality's aktivitetsbidrag rules, shared by the DAK analysis and the overview page.
/// Amounts are kronor and always formatted as Swedish, whatever the browser's language (request localization may pick another culture).
/// </summary>
internal static partial class AktivitetsbidragText
{
    private static readonly CultureInfo Sv = CultureInfo.GetCultureInfo("sv-SE");

    [GeneratedRegex(@"\s+\d{4}$")]
    private static partial Regex TrailingYear();

    /// <summary>"Göteborg 2026" → "Göteborg".</summary>
    public static string KommunNamn(AktivitetsbidragSettings s) => TrailingYear().Replace(s.Namn, string.Empty);

    /// <summary>8 → "8", 9.89 → "9,89", 3.5 → "3,50".</summary>
    public static string Tal(decimal belopp) =>
        belopp == decimal.Truncate(belopp) ? belopp.ToString("N0", Sv) : belopp.ToString("N2", Sv);

    public static string Kr(decimal belopp) => $"{Tal(belopp)} kr";

    private static string Intervall(IEnumerable<decimal> belopp)
    {
        var list = belopp.ToList();
        var min = list.Min();
        var max = list.Max();
        return min == max ? Kr(min) : $"{Tal(min)}–{Tal(max)} kr";
    }

    public static string Berakningstyp(BidragsBerakningstyp typ) => typ switch
    {
        BidragsBerakningstyp.Fast => "Fasta belopp",
        BidragsBerakningstyp.Pott => "Pott per termin",
        BidragsBerakningstyp.PottKvartal => "Pott per kvartal",
        BidragsBerakningstyp.PottTimmar => "Pott efter timmar",
        BidragsBerakningstyp.Poang => "Poäng",
        _ => typ.ToString(),
    };

    public static bool HarNagotBelopp(AktivitetsbidragSettings s) =>
        s.BeloppPerFlicka > 0 || s.BeloppPerPojke > 0 || s.AldersBelopp.Count > 0 || s.BeloppPerLedare > 0
        || s.BeloppPerSammankomst > 0 || s.AldersBeloppPerSammankomst.Count > 0;

    /// <summary>Highest amount per participant, for sorting.</summary>
    public static decimal MaxPerDeltagare(AktivitetsbidragSettings s) =>
        s.AldersBelopp.Count > 0 ? s.AldersBelopp.Max(b => b.Belopp) : Math.Max(s.BeloppPerFlicka, s.BeloppPerPojke);

    /// <summary>Highest amount per meeting, for sorting.</summary>
    public static decimal MaxPerSammankomst(AktivitetsbidragSettings s) =>
        s.BeloppPerSammankomst + (s.AldersBeloppPerSammankomst.Count > 0 ? s.AldersBeloppPerSammankomst.Max(b => b.Belopp) : 0);

    public static string DeltagareKort(AktivitetsbidragSettings s)
    {
        if (s.AldersBelopp.Count > 0)
            return Intervall(s.AldersBelopp.Select(b => b.Belopp));
        if (s.BeloppPerFlicka == s.BeloppPerPojke)
            return s.BeloppPerFlicka > 0 ? Kr(s.BeloppPerFlicka) : "–";
        return $"F {Tal(s.BeloppPerFlicka)} / P {Tal(s.BeloppPerPojke)} kr";
    }

    public static string? DeltagareLang(AktivitetsbidragSettings s)
    {
        if (s.AldersBelopp.Count > 0)
            return "Per deltagare och sammankomst efter ålder: "
                + string.Join(", ", s.AldersBelopp.Select(b => $"{b.MinAlder}–{b.MaxAlder} år {Kr(b.Belopp)}"));
        if (s.BeloppPerFlicka == s.BeloppPerPojke)
            return s.BeloppPerFlicka > 0 ? $"{Kr(s.BeloppPerFlicka)} per deltagare och sammankomst" : null;
        return $"{Kr(s.BeloppPerFlicka)} per flicka och {Kr(s.BeloppPerPojke)} per pojke och sammankomst";
    }

    public static string LedareKort(AktivitetsbidragSettings s) => s.BeloppPerLedare > 0 ? Kr(s.BeloppPerLedare) : "–";

    public static string? LedareLang(AktivitetsbidragSettings s) =>
        s.BeloppPerLedare <= 0
            ? null
            : $"{Kr(s.BeloppPerLedare)} per ledare och sammankomst"
              + (s.MaxAntalLedareMedBidrag is { } max ? $", högst {max} ledare per sammankomst ger bidrag" : string.Empty);

    public static string SammankomstKort(AktivitetsbidragSettings s)
    {
        if (s.AldersBeloppPerSammankomst.Count > 0)
            return Intervall(s.AldersBeloppPerSammankomst.Select(b => s.BeloppPerSammankomst + b.Belopp));
        return s.BeloppPerSammankomst > 0 ? Kr(s.BeloppPerSammankomst) : "–";
    }

    public static string SammankomstLang(AktivitetsbidragSettings s)
    {
        if (s.AldersBeloppPerSammankomst.Count == 0)
            return $"{s.BeloppPerSammankomst.ToString("N2", Sv)} kr per godkänd sammankomst";

        var aldrar = string.Join(", ", s.AldersBeloppPerSammankomst.Select(b => $"{b.MinAlder}–{b.MaxAlder} år {(s.BeloppPerSammankomst + b.Belopp).ToString("N2", Sv)} kr"));
        return $"per godkänd sammankomst efter åldern hos flertalet deltagare: {aldrar}";
    }

    /// <summary>The requirements a meeting must meet, e.g. "Deltagare 7–25 år", "Minst 3 deltagare".</summary>
    public static IEnumerable<string> Krav(AktivitetsbidragSettings s)
    {
        yield return $"Deltagare {s.MinAlderDeltagare}–{s.MaxAlderDeltagare} år";
        yield return $"Minst {s.MinAntalDeltagare} deltagare";
        if (s.MaxAntalDeltagare is { } maxDeltagare)
            yield return $"Högst {maxDeltagare} deltagare ger bidrag";
        if (s.MaxDeltagarePerLedare is { } perLedare)
            yield return $"Högst {perLedare} deltagare per ledare";
        yield return $"Minst {s.MinAntalLedare} ledare från {s.MinAlderLedare} år";
        yield return $"Minst {s.MinSammankomstMinuter} minuter";
    }
}
