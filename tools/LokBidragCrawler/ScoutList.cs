using System.Text.RegularExpressions;

// Antal scoutkårer per kommun enligt Scouternas "Hitta scoutkår". Sidan bäddar in alla kårer i HTML-koden (Next.js),
// och varje kår har en länk som /hitta-scoutkar/<län>/<kommun>/<kår>/.
internal static partial class ScoutList
{
    private const string Url = "https://www.scouterna.se/hitta-scoutkar/";

    // Nyckel: kommunnamnet i SKR-listan. Kommuner utan kår saknas i resultatet.
    public static async Task<Dictionary<string, int>> FetchAsync(HttpClient http, IEnumerable<Kommun> kommuner, CancellationToken ct)
    {
        var html = await http.GetStringAsync(Url, ct);

        // Scouterna skriver kommunen i genitiv och med varianter, t.ex. "goteborgs-kommun", "falu-kommun", "habo-kommun-2"
        // och både "stromsund-kommun" och "stromsunds-kommun". Exakta namn går före genitivformer.
        var byCandidate = new Dictionary<string, string>(StringComparer.Ordinal);
        var names = kommuner.Select(k => k.Namn).ToList();
        foreach (var namn in names)
            byCandidate.TryAdd(SlugOf(namn), namn);
        foreach (var namn in names)
        {
            var slug = SlugOf(namn);
            byCandidate.TryAdd(slug + "s", namn);
            if (slug.EndsWith('n'))
                byCandidate.TryAdd(slug[..^1], namn); // Falun -> falu
        }

        var result = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var unknown = new HashSet<string>();
        foreach (var karLink in GroupLink().Matches(html).Select(m => m.Value).Distinct())
        {
            var municipality = GroupLink().Match(karLink).Groups[1].Value;
            var key = KommunSuffix().Replace(municipality, string.Empty);
            if (byCandidate.TryGetValue(key, out var namn))
                result[namn] = result.GetValueOrDefault(namn) + 1;
            else
                unknown.Add(municipality);
        }

        if (unknown.Count > 0)
            Console.WriteLine($"Scoutkårer: okänd kommun för {string.Join(", ", unknown.Order())}.");
        return result;
    }

    private static string SlugOf(string name)
    {
        var s = name.ToLowerInvariant().Replace('å', 'a').Replace('ä', 'a').Replace('ö', 'o').Replace('é', 'e').Replace('ü', 'u');
        return NonSlug().Replace(s, "-").Trim('-');
    }

    [GeneratedRegex(@"https://www\.scouterna\.se/hitta-scoutkar/[a-z0-9-]+/([a-z0-9-]+)/[a-z0-9-]+/")]
    private static partial Regex GroupLink();

    [GeneratedRegex(@"-(?:kommun|stad)(?:-\d+)?$")]
    private static partial Regex KommunSuffix();

    [GeneratedRegex(@"[^a-z0-9]+")]
    private static partial Regex NonSlug();
}
