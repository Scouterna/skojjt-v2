using System.IO.Compression;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading.Channels;
using UglyToad.PdfPig;
using UglyToad.PdfPig.DocumentLayoutAnalysis.TextExtractor;

// LOK-bidragsinsamlare
// Hämtar Sveriges kommuner från SKR, letar upp sidor om aktivitetsbidrag/LOK-stöd
// på varje kommuns webbplats och sparar resultatet som markdown.
//
// Användning:
//   dotnet run --project tools/LokBidragCrawler -- [--out docs/lok-bidrag] [--only Jönköping,Göteborg] [--force] [--parallel 6] [--no-cache]
//   dotnet run --project tools/LokBidragCrawler -- --missing --scout --without-amounts   (kommuner som saknas i katalogen och har scoutkår)
//
// AI (valfritt, OpenAI-kompatibelt chat completions-API):
//   AI_API_KEY / OPENAI_API_KEY  - API-nyckel (krävs för AI-sammanfattning)
//   AI_ENDPOINT                  - default https://api.openai.com/v1/chat/completions
//                                  (GitHub Models: https://models.github.ai/inference/chat/completions)
//   AI_MODEL                     - default gpt-4o-mini
// Lokalt via Ollama (har företräde om satt):
//   OLLAMA_MODEL                 - t.ex. gemma4 eller qwen2.5-coder
//   OLLAMA_HOST                  - default http://localhost:11434
// Utan nyckel används nyckelordsbaserad utdragning av relevanta textstycken.

var options = Options.Parse(args);

using var http = CreateHttpClient();
var ai = AiClient.FromEnvironment(http, options.AiParallel, options.NoCache ? null : options.CacheDir);
Console.WriteLine(ai is null
    ? "AI: ingen API-nyckel hittad, använder nyckelordsutdragning."
    : $"AI: använder {ai.Model} via {ai.Endpoint}");

// Utan OLLAMA_NUM_PARALLEL kör Ollama ett anrop i taget och köar resten, oavsett --ai-parallel.
if (ai is { IsOllama: true, MaxParallel: > 1 }
    && !(int.TryParse(Environment.GetEnvironmentVariable("OLLAMA_NUM_PARALLEL"), out var ollamaSlots) && ollamaSlots > 1))
{
    Console.WriteLine("AI: OBS! OLLAMA_NUM_PARALLEL är inte satt, så Ollama tolkar troligen bara en kommun i taget. "
        + "Sätt t.ex. OLLAMA_NUM_PARALLEL=4 som miljövariabel och starta om Ollama för att köra flera anrop parallellt.");
}
Console.WriteLine($"Utdata: {Path.GetFullPath(options.OutDir)}");

if (ai is not null && await ai.CheckAsync(CancellationToken.None) is { } aiError)
{
    Console.Error.WriteLine($"AI: {aiError} Avbryter utan att ändra några filer.");
    Environment.ExitCode = 1;
    return;
}

if (options.CatalogOnly)
{
    await Catalog.UpdateAsync(options, ai, CancellationToken.None);
    ai?.WriteStatistics();
    return;
}

Directory.CreateDirectory(options.KommunDir);
var kommuner = await SkrList.FetchAsync(http);
Console.WriteLine($"Hittade {kommuner.Count} kommuner hos SKR.");
var allaKommuner = kommuner;

if (options.Only.Count > 0)
    kommuner = kommuner.Where(k => options.Only.Contains(k.Namn, StringComparer.OrdinalIgnoreCase)).ToList();

if (options.Missing)
{
    var inCatalog = Catalog.ReadCodes(options.CatalogPath);
    kommuner = kommuner.Where(k => Catalog.FindCode(k.Namn) is not { } kod || !inCatalog.Contains(kod)).ToList();
    Console.WriteLine($"{kommuner.Count} kommuner saknas i katalogen.");
}

if (options.ScoutOnly)
{
    // Matchningen behöver alla kommuner, så att t.ex. "stromsunds-kommun" inte tolkas som en annan kommun.
    var karer = await ScoutList.FetchAsync(http, allaKommuner, CancellationToken.None);
    var utanKar = kommuner.Where(k => !karer.ContainsKey(k.Namn)).Select(k => k.Namn).ToList();
    // Flest kårer först, så att de viktigaste kommunerna blir klara först.
    kommuner = kommuner.Where(k => karer.ContainsKey(k.Namn)).OrderByDescending(k => karer[k.Namn]).ToList();
    Console.WriteLine($"{kommuner.Count} kommuner med scoutkår ({kommuner.Sum(k => karer[k.Namn])} kårer)."
        + (utanKar.Count > 0 ? $" Utan kår: {string.Join(", ", utanKar)}." : string.Empty));
}

// Katalogsteget tolkar då bara de utvalda kommunerna.
if (options.Missing || options.ScoutOnly)
{
    foreach (var k in kommuner)
        options.Only.Add(k.Namn);
}

// Crawling och AI körs som två separata steg så att väntan på AI inte blockerar hämtningen av sidor.
var done = 0;
var crawled = Channel.CreateUnbounded<(Kommun Kommun, CrawlResult Result)>();

var crawling = Task.Run(async () =>
{
    try
    {
        await Parallel.ForEachAsync(kommuner, new ParallelOptions { MaxDegreeOfParallelism = options.Parallel }, async (kommun, ct) =>
        {
            if (!options.Force && !options.Missing && File.Exists(KommunFile(kommun)) && !NeedsRetry(KommunFile(kommun)))
            {
                Interlocked.Increment(ref done);
                return;
            }

            try
            {
                await crawled.Writer.WriteAsync((kommun, await Crawler.FindAsync(http, kommun, options.MaxPages, ct)), ct);
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                await SaveAsync(kommun, $"## {kommun.Namn}\n\nWebbplats: {kommun.Url}\n\n**Fel:** {ex.Message}\n", ct);
            }
        });
    }
    finally
    {
        crawled.Writer.Complete();
    }
});

// Ett fel för en kommun (t.ex. en fil som är låst av IDE:n eller antivirus) får inte avbryta hela körningen.
await Parallel.ForEachAsync(crawled.Reader.ReadAllAsync(), new ParallelOptions { MaxDegreeOfParallelism = ai?.MaxParallel ?? 1 }, async (item, ct) =>
{
    try
    {
        await SaveAsync(item.Kommun, await Report.BuildAsync(item.Kommun, item.Result, ai, ct), ct);
    }
    catch (Exception ex) when (!ct.IsCancellationRequested)
    {
        Console.WriteLine($"{item.Kommun.Namn}: {ex.Message}");
        try
        {
            await SaveAsync(item.Kommun, $"## {item.Kommun.Namn}\n\nWebbplats: {item.Kommun.Url}\n\n**Fel:** {ex.Message}\n", ct);
        }
        catch (Exception) when (!ct.IsCancellationRequested)
        {
            // Filen gick inte att skriva alls; en tidigare fil ligger kvar oförändrad.
        }
    }
});
await crawling;

Report.WriteIndex(options);
Console.WriteLine($"Sammanställning: {Path.Combine(options.OutDir, "lok-bidrag.md")}");

if (!options.SkipCatalog)
    await Catalog.UpdateAsync(options, ai, CancellationToken.None);

ai?.WriteStatistics();
Console.WriteLine("Klart.");

string KommunFile(Kommun kommun) => Path.Combine(options.KommunDir, Slug(kommun.Namn) + ".md");

// Kommuner där ingen sida hittades förra gången söks igen, så att förbättringar i crawlern och nya sidor kommer med.
static bool NeedsRetry(string path)
{
    var markdown = File.ReadAllText(path);
    return markdown.Contains("Ingen sida om aktivitetsbidrag", StringComparison.Ordinal) || markdown.Contains("**Fel:**", StringComparison.Ordinal);
}

async Task SaveAsync(Kommun kommun, string markdown, CancellationToken ct)
{
    await TextFile.WriteAsync(KommunFile(kommun), markdown, ct);
    Console.WriteLine($"[{Interlocked.Increment(ref done)}/{kommuner.Count}] {kommun.Namn}");
}

static HttpClient CreateHttpClient()
{
    var handler = new SocketsHttpHandler
    {
        AutomaticDecompression = DecompressionMethods.All,
        AllowAutoRedirect = true,
        MaxAutomaticRedirections = 10,
        PooledConnectionLifetime = TimeSpan.FromMinutes(5),
    };
    var client = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(25) };
    client.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (compatible; SkojjtLokBidragCrawler/1.0; +https://github.com/Scouterna/skojjt-v2)");
    client.DefaultRequestHeaders.AcceptLanguage.ParseAdd("sv-SE,sv;q=0.9");
    return client;
}

static string Slug(string name)
{
    // "aa" för å så att Habo och Håbo inte får samma filnamn.
    var map = new Dictionary<char, string> { ['å'] = "aa", ['ä'] = "a", ['ö'] = "o", ['é'] = "e", ['ü'] = "u" };
    var sb = new StringBuilder();
    foreach (var c in name.ToLowerInvariant())
    {
        if (map.TryGetValue(c, out var r)) sb.Append(r);
        else if (char.IsLetterOrDigit(c)) sb.Append(c);
        else sb.Append('-');
    }
    return Regex.Replace(sb.ToString(), "-+", "-").Trim('-');
}

internal sealed record Kommun(string Namn, string Url);

// Vissa modeller skriver jämförelser som LaTeX, t.ex. "$\ge 2$", vilket syns som råtext i katalogen och i markdown.
internal static partial class PlainText
{
    private static readonly Dictionary<string, string> Commands = new(StringComparer.Ordinal)
    {
        ["ge"] = "≥", ["geq"] = "≥", ["le"] = "≤", ["leq"] = "≤", ["times"] = "×", ["cdot"] = "·",
        ["approx"] = "≈", ["neq"] = "≠", ["ne"] = "≠", ["pm"] = "±", ["to"] = "→", ["rightarrow"] = "→",
        ["%"] = "%", ["$"] = "$", [","] = " ", [" "] = " ",
    };

    public static string FromLatex(string text) =>
        InlineMath().Replace(text, m =>
        {
            var math = Command().Replace(m.Groups[1].Value, c => Commands.TryGetValue(c.Groups[1].Value, out var r) ? r : c.Value);
            math = TextCommand().Replace(math, "$1");
            return math.Contains('\\') ? m.Value : Regex.Replace(math, @"\s+", " ").Trim();
        });

    [GeneratedRegex(@"\$([^$\n]*\\[^$\n]*)\$")]
    private static partial Regex InlineMath();

    [GeneratedRegex(@"\\([a-zA-Z]+|[%$, ])")]
    private static partial Regex Command();

    [GeneratedRegex(@"\\(?:text|mathrm)\{([^}]*)\}")]
    private static partial Regex TextCommand();
}

// HasAmounts: sidan anger belopp i kronor ihop med deltagare/sammankomst/ledare. Många kommuner har reglerna på en sida
// och beloppen i ett separat beslut eller en bilaga, och utan belopp kan katalogen inte räkna bidraget.
internal sealed record PageHit(string Url, string Title, string Text, int Score, bool HasAmounts);

internal sealed record CrawlResult(IReadOnlyList<PageHit> Hits, int PagesVisited);

internal sealed class Options
{
    // Visual Studio startar programmet i bin-katalogen, så standardsökvägarna utgår från repots rot.
    private static readonly string RepoRoot =
        FindRepoRoot(Directory.GetCurrentDirectory())
        ?? FindRepoRoot(AppContext.BaseDirectory)
        ?? Directory.GetCurrentDirectory();

    public string OutDir { get; private set; } = Path.Combine(RepoRoot, "docs", "lok-bidrag");
    public string KommunDir => Path.Combine(OutDir, "kommuner");
    public HashSet<string> Only { get; } = new(StringComparer.OrdinalIgnoreCase);
    public bool Force { get; private set; }
    public int Parallel { get; private set; } = 24;
    public int AiParallel { get; private set; } = 8;
    public bool SkipCatalog { get; private set; }
    public bool CatalogOnly { get; private set; }
    public bool NoCache { get; private set; }
    public bool Missing { get; private set; }
    public bool ScoutOnly { get; private set; }
    public bool WithoutAmounts { get; private set; }

    // Kommuner som saknas har oftast redan sökts igenom en gång utan träff, så de får en större sidbudget.
    public int MaxPages => _maxPages ?? (Missing ? 150 : 60);
    private int? _maxPages;
    public string CacheDir => Path.Combine(OutDir, ".ai-cache");
    public string CatalogPath { get; private set; } = Path.Combine(RepoRoot, "src", "Skojjt.Web", "wwwroot", "data", "aktivitetsbidrag.json");

    private static string? FindRepoRoot(string start)
    {
        for (var dir = new DirectoryInfo(start); dir is not null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "skojjt.slnx")))
                return dir.FullName;
        }
        return null;
    }

    public static Options Parse(string[] args)
    {
        var o = new Options();
        for (var i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--out": o.OutDir = args[++i]; break;
                case "--force": o.Force = true; break;
                case "--skip-catalog": o.SkipCatalog = true; break;
                case "--catalog-only": o.CatalogOnly = true; break;
                case "--no-cache": o.NoCache = true; break;
                case "--missing": o.Missing = true; break;
                case "--scout": o.ScoutOnly = true; break;
                case "--without-amounts": o.WithoutAmounts = true; break;
                case "--max-pages": o._maxPages = int.Parse(args[++i]); break;
                case "--catalog": o.CatalogPath = args[++i]; break;
                case "--parallel": o.Parallel = int.Parse(args[++i]); break;
                case "--ai-parallel": o.AiParallel = int.Parse(args[++i]); break;
                case "--only":
                    foreach (var n in args[++i].Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                        o.Only.Add(n);
                    break;
            }
        }
        return o;
    }
}

internal static class Html
{
    private static readonly Regex StripBlocks = new(@"<(script|style|noscript|svg|head|nav|footer)[^>]*>.*?</\1>", RegexOptions.Singleline | RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex BlockTags = new(@"</?(p|div|li|h[1-6]|tr|br|section|article|ul|ol|table)[^>]*>", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex Tags = new(@"<[^>]+>", RegexOptions.Compiled);
    private static readonly Regex Links = new(@"<a\s[^>]*href\s*=\s*[""']([^""'#]+)[""'][^>]*>(.*?)</a>", RegexOptions.Singleline | RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex TitleRx = new(@"<title[^>]*>(.*?)</title>", RegexOptions.Singleline | RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public static string ToText(string html)
    {
        var s = StripBlocks.Replace(html, " ");
        s = BlockTags.Replace(s, "\n");
        s = Tags.Replace(s, " ");
        s = WebUtility.HtmlDecode(s);
        var lines = s.Split('\n')
            .Select(l => Regex.Replace(l, @"[ \t\u00a0]+", " ").Trim())
            .Where(l => l.Length > 0);
        return string.Join('\n', lines);
    }

    public static string Title(string html)
    {
        var m = TitleRx.Match(html);
        return m.Success ? WebUtility.HtmlDecode(Regex.Replace(m.Groups[1].Value, @"\s+", " ").Trim()) : string.Empty;
    }

    public static IEnumerable<(Uri Url, string Text)> GetLinks(string html, Uri baseUri)
    {
        foreach (Match m in Links.Matches(html))
        {
            var href = WebUtility.HtmlDecode(m.Groups[1].Value.Trim());
            if (href.StartsWith("mailto:", StringComparison.OrdinalIgnoreCase) ||
                href.StartsWith("tel:", StringComparison.OrdinalIgnoreCase) ||
                href.StartsWith("javascript:", StringComparison.OrdinalIgnoreCase))
                continue;
            if (!Uri.TryCreate(baseUri, href, out var uri)) continue;
            if (uri.Scheme is not ("http" or "https")) continue;
            var text = WebUtility.HtmlDecode(Regex.Replace(Tags.Replace(m.Groups[2].Value, " "), @"\s+", " ").Trim());
            yield return (uri, text);
        }
    }
}

internal static class SkrList
{
    private const string Url = "https://skr.se/kommunerochregioner/kommunerlista.8288.html";

    public static async Task<List<Kommun>> FetchAsync(HttpClient http)
    {
        var html = await http.GetStringAsync(Url);
        var result = new List<Kommun>();
        foreach (Match list in Regex.Matches(html, @"<ul class=""\s*lp-link-list[^""]*"">(.*?)</ul>", RegexOptions.Singleline))
        {
            foreach (Match a in Regex.Matches(list.Groups[1].Value, @"<a href=""(https?://[^""]+)""[^>]*>([^<]+)<", RegexOptions.Singleline))
            {
                var name = WebUtility.HtmlDecode(a.Groups[2].Value).Trim();
                if (name.Length > 0 && !result.Any(k => k.Namn == name))
                    result.Add(new Kommun(name, a.Groups[1].Value));
            }
        }
        return result;
    }
}

internal static class Crawler
{
    // Ord i länktext/URL som leder mot föreningsbidrag. URL:er saknar ofta å, ä och ö (t.ex. /lokalt-aktivitetsstod).
    // Beloppen står ofta i ett eget dokument, t.ex. "Bidragsbelopp 2026" eller "Bidragsbestämmelser".
    private static readonly (string Word, int Weight)[] LinkWords =
    [
        ("aktivitetsbidrag", 60), ("aktivitetsstöd", 60), ("aktivitetsstod", 60), ("lok-stöd", 60), ("lok-stod", 60),
        ("lokstöd", 60), ("lokstod", 60), ("lok", 25),
        ("föreningsbidrag", 35), ("foreningsbidrag", 35), ("föreningsstöd", 35), ("foreningsstod", 35),
        ("bidragsbelopp", 30), ("bidragsnivå", 30), ("bidragsniva", 30), ("bidragsregler", 30),
        ("bidragsbestämmelser", 30), ("bidragsbestammelser", 30), ("belopp", 15), ("bestämmelser", 10), ("bestammelser", 10),
        ("riktlinjer", 10), ("regelverk", 10),
        ("bidrag", 20), ("stöd", 8), ("stod", 4), ("förening", 15), ("forening", 15), ("fritid", 10), ("idrott", 6),
    ];

    // "9 kr per deltagartillfälle", "75 kronor/sammankomst", och i tabeller omvänt: "Deltagartillfälle 7-20 år 9 kr".
    private static readonly Regex AmountNearActivity = new(
        @"\d+(?:[,.]\d+)?\s*(?:kr\b|kronor|:-)[^\n]{0,40}(?:deltagar|sammankomst|ledar|aktivitetstillf|närvaro)"
        + @"|(?:deltagar|sammankomst|ledar)\w*[^\n\d]{0,40}(?:\d+\s*[-–]\s*\d+\s*år[^\n\d]{0,20})?\d+(?:[,.]\d+)?\s*(?:kr\b|kronor|:-)",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static bool HasAmounts(string text) => AmountNearActivity.IsMatch(text);

    // Ord i sidtext som tyder på att sidan beskriver aktivitetsbidraget.
    private static readonly (string Word, int Weight)[] PageWords =
    [
        ("aktivitetsbidrag", 20), ("lokalt aktivitetsstöd", 25), ("aktivitetsstöd", 15), ("lok-stöd", 20),
        ("sammankomst", 10), ("deltagartillfälle", 10), ("per deltagare", 15), ("kr/deltagare", 20),
        ("kronor/deltagare", 20), ("kr per deltagare", 20), ("kronor per deltagare", 20), ("7-25 år", 8), ("7–25 år", 8),
    ];

    private static readonly string[] SearchPaths =
    [
        "/sok.html?query=aktivitetsbidrag",
        "/sok?q=aktivitetsbidrag",
        "/sok?query=aktivitetsbidrag",
        "/search?q=aktivitetsbidrag",
        "/sok.4.html?query=aktivitetsbidrag",
    ];

    public static async Task<CrawlResult> FindAsync(HttpClient http, Kommun kommun, int maxPages, CancellationToken ct)
    {
        var start = new Uri(kommun.Url);
        var visited = new HashSet<string>();
        var queue = new PriorityQueue<(Uri Url, int Depth), int>();
        var hits = new List<PageHit>();
        string? rootHost = null;
        Uri? root = null;
        var sitemapTried = false;
        var budget = maxPages;

        queue.Enqueue((start, 0), 0);
        foreach (var path in SearchPaths)
            queue.Enqueue((new Uri(start, path), 1), -40);

        while (visited.Count < budget)
        {
            // Vissa webbplatser bygger menyn med JavaScript, så att länkarna saknas i HTML-koden, och på stora
            // webbplatser leder menylänkarna ofta fel. Då ger sitemap direkta länkar till föreningsbidragen.
            // Det gäller också när reglerna hittats men inte beloppen, som ofta ligger i ett annat dokument.
            if (root is not null && !sitemapTried && !hits.Any(h => h.HasAmounts) && (queue.Count == 0 || visited.Count >= maxPages / 2))
            {
                sitemapTried = true;
                var sitemapLinks = await GetSitemapLinksAsync(http, root, ct);
                foreach (var link in sitemapLinks)
                    queue.Enqueue((link, 1), -ScoreLink(link, string.Empty));
                if (sitemapLinks.Count > 0) budget += maxPages * 2 / 3;
            }
            if (queue.Count == 0) break;

            var (url, depth) = queue.Dequeue();
            var key = url.GetLeftPart(UriPartial.Query).TrimEnd('/').ToLowerInvariant();
            if (!visited.Add(key)) continue;

            string html;
            Uri finalUri;
            try
            {
                using var resp = await GetWithRetryAsync(http, url, ct);
                if (!resp.IsSuccessStatusCode) continue;
                var media = resp.Content.Headers.ContentType?.MediaType ?? "text/html";
                finalUri = resp.RequestMessage?.RequestUri ?? url;
                if (media.Equals("application/pdf", StringComparison.OrdinalIgnoreCase))
                {
                    if (Environment.GetEnvironmentVariable("LOK_VERBOSE") == "1")
                        Console.WriteLine($"  [{kommun.Namn}] d{depth} {finalUri}");
                    if (ReadPdf(await resp.Content.ReadAsByteArrayAsync(ct), finalUri) is { } pdf && !hits.Any(h => h.Url == pdf.Url))
                        hits.Add(pdf);
                    if (HasEnoughHits(hits)) break;
                    continue;
                }
                if (!media.Contains("html", StringComparison.OrdinalIgnoreCase)) continue;
                html = await resp.Content.ReadAsStringAsync(ct);
            }
            catch (Exception) when (!ct.IsCancellationRequested)
            {
                continue;
            }

            rootHost ??= BaseHost(finalUri.Host);
            root ??= finalUri;
            if (Environment.GetEnvironmentVariable("LOK_VERBOSE") == "1")
                Console.WriteLine($"  [{kommun.Namn}] d{depth} {finalUri}");
            var text = Html.ToText(html);
            var score = ScorePage(text);
            if (score >= 40 && !IsSearchPage(finalUri) && !hits.Any(h => h.Url == finalUri.ToString()))
                hits.Add(new PageHit(finalUri.ToString(), Html.Title(html), text, score, HasAmounts(text)));

            // Bra träff: sluta leta efter fler.
            if (HasEnoughHits(hits)) break;
            if (depth >= 7) continue;

            foreach (var (link, linkText) in Html.GetLinks(html, finalUri))
            {
                if (BaseHost(link.Host) != rootHost) continue;
                if (Regex.IsMatch(link.AbsolutePath, @"\.(docx?|xlsx?|jpg|png|zip)$", RegexOptions.IgnoreCase)) continue;
                var linkScore = ScoreLink(link, linkText);
                if (linkScore <= 0) continue;
                queue.Enqueue((link, depth + 1), -linkScore + depth * 2);
            }
        }

        if (rootHost is null)
            throw new HttpRequestException("Webbplatsen kunde inte nås.");

        // De tre bästa sidorna, men alltid minst en med belopp om någon hittades; den kan ha lägre poäng än regelsidorna.
        var selected = hits.OrderByDescending(h => h.Score).Take(3).ToList();
        if (!selected.Any(h => h.HasAmounts) && hits.Where(h => h.HasAmounts).MaxBy(h => h.Score) is { } withAmounts)
            selected[^1] = withAmounts;
        return new CrawlResult(selected, visited.Count);
    }

    // Bra träff: två sidor med hög poäng, varav minst en med belopp.
    private static bool HasEnoughHits(List<PageHit> hits) => hits.Count(h => h.Score >= 90) >= 2 && hits.Any(h => h.HasAmounts);

    // Sökresultat nämner ordet men innehåller inte reglerna. Andra frågesträngar kan vara riktiga sidor, t.ex. goteborg.se/wps/portal?uri=gbglnk:Aktivitetsbidrag.
    // Täcker t.ex. Sitevision (sv.query), WordPress (?s=) och egna söksidor som /sok?term= eller /search.html?keyword=.
    private static readonly Regex SearchQuery = new(
        @"[?&](?:q|query|searchquery|search|searchterm|searchtext|searchstring|s|sok|sök|soktext|söktext|sokord|sökord|sv\.query|term|keyword|keywords|keys|fulltext)=",
        RegexOptions.IgnoreCase);
    private static readonly Regex SearchPath = new(@"/(?:sok|sök|soek|search)(?:\.\d+)?(?:\.html?)?/?$", RegexOptions.IgnoreCase);
    private static readonly Regex SearchTermValue = new(@"^[\p{L}\d\s\-]*\b(?:aktivitetsbidrag\w*|aktivitetsstöd\w*|lok-?stöd\w*|lok)\b[\p{L}\d\s\-]*$", RegexOptions.IgnoreCase);

    private static bool IsSearchPage(Uri url)
    {
        var query = Uri.UnescapeDataString(url.Query);
        return SearchQuery.IsMatch(query)
            || (query.Length > 1 && SearchPath.IsMatch(Uri.UnescapeDataString(url.AbsolutePath)))
            || HasSearchTermValue(url);
    }

    // Okända sökparametrar (t.ex. Drupal /search/node?keys=aktivitetsbidrag): ett värde som bara är fritext med sökordet.
    // Länkidentifierare som Göteborgs ?uri=gbglnk:Aktivitetsbidrag innehåller andra tecken och räknas inte.
    private static bool HasSearchTermValue(Uri url) =>
        url.Query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries)
            .Select(p => p.Split('=', 2))
            .Where(kv => kv.Length == 2)
            .Select(kv => Uri.UnescapeDataString(kv[1].Replace('+', ' ')))
            .Any(v => SearchTermValue.IsMatch(v));

    // Behåller de mest relevanta sidorna, eftersom reglerna ofta står långt in i dokumentet och AI:n bara får början av texten.
    private static PageHit? ReadPdf(byte[] content, Uri url)
    {
        const int maxLength = 11000;
        using var document = PdfDocument.Open(content);
        var pages = document.GetPages()
            .Select(p => (p.Number, Text: ContentOrderTextExtractor.GetText(p)))
            .Select(p => (p.Number, p.Text, Score: ScorePage(p.Text)))
            .Where(p => p.Score > 0)
            .OrderByDescending(p => p.Score)
            .ToList();
        if (pages.Count == 0 || pages[0].Score < 40) return null;

        var selected = new List<(int Number, string Text, int Score)>();
        var length = 0;
        foreach (var page in pages)
        {
            if (selected.Count > 0 && length + page.Text.Length > maxLength) continue;
            selected.Add(page);
            length += page.Text.Length;
        }

        var text = string.Join("\n\n", selected.OrderBy(p => p.Number).Select(p => $"[Sida {p.Number}]\n{p.Text}"));
        var title = $"{Path.GetFileName(Uri.UnescapeDataString(url.AbsolutePath))}, sidan {pages[0].Number}";
        return new PageHit($"{url.AbsoluteUri}#page={pages[0].Number}", title, text, pages[0].Score, HasAmounts(text));
    }

    private static async Task<List<Uri>> GetSitemapLinksAsync(HttpClient http, Uri root, CancellationToken ct)
    {
        const int maxSitemaps = 15;
        var host = BaseHost(root.Host);
        var links = new List<Uri>();
        var seen = new HashSet<string>();
        var sitemaps = new Queue<Uri>();
        foreach (var url in await GetRobotsSitemapsAsync(http, root, ct))
            sitemaps.Enqueue(url);
        sitemaps.Enqueue(new Uri(root, "/sitemap.xml"));
        for (var read = 0; read < maxSitemaps && sitemaps.TryDequeue(out var sitemap); read++)
        {
            if (!seen.Add(sitemap.AbsoluteUri)) continue;
            string xml;
            try
            {
                using var resp = await GetWithRetryAsync(http, sitemap, ct);
                if (!resp.IsSuccessStatusCode) continue;
                xml = Decode(await resp.Content.ReadAsByteArrayAsync(ct));
            }
            catch (Exception) when (!ct.IsCancellationRequested)
            {
                continue;
            }

            var isIndex = xml.Contains("<sitemapindex", StringComparison.OrdinalIgnoreCase);
            var locs = Regex.Matches(xml, @"<loc>\s*([^<]+?)\s*</loc>", RegexOptions.IgnoreCase).Select(m => WebUtility.HtmlDecode(m.Groups[1].Value)).ToList();
            // Textformatet har en adress per rad.
            if (locs.Count == 0 && !xml.TrimStart().StartsWith('<'))
                locs = xml.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).Where(l => l.StartsWith("http", StringComparison.OrdinalIgnoreCase)).ToList();
            foreach (var loc in locs)
            {
                if (!Uri.TryCreate(loc, UriKind.Absolute, out var link) || BaseHost(link.Host) != host) continue;
                if (isIndex) sitemaps.Enqueue(link);
                else if (ScoreLink(link, string.Empty) > 0) links.Add(link);
            }
        }
        return links;
    }

    // Sitevision m.fl. lägger sitemaps i robots.txt och komprimerar dem (sitemap1.xml.gz).
    private static async Task<List<Uri>> GetRobotsSitemapsAsync(HttpClient http, Uri root, CancellationToken ct)
    {
        try
        {
            using var resp = await GetWithRetryAsync(http, new Uri(root, "/robots.txt"), ct);
            if (!resp.IsSuccessStatusCode) return [];
            var robots = await resp.Content.ReadAsStringAsync(ct);
            return Regex.Matches(robots, @"^\s*sitemap:\s*(\S+)", RegexOptions.IgnoreCase | RegexOptions.Multiline)
                .Select(m => Uri.TryCreate(m.Groups[1].Value, UriKind.Absolute, out var url) ? url : null)
                .OfType<Uri>()
                .ToList();
        }
        catch (Exception) when (!ct.IsCancellationRequested)
        {
            return [];
        }
    }

    private static string Decode(byte[] content)
    {
        if (content is [0x1f, 0x8b, ..])
        {
            using var gzip = new GZipStream(new MemoryStream(content), CompressionMode.Decompress);
            using var reader = new StreamReader(gzip, Encoding.UTF8);
            return reader.ReadToEnd();
        }
        return Encoding.UTF8.GetString(content);
    }

    // Många samtidiga hämtningar ger ibland tillfälliga fel; utan nytt försök tappas hela kommunen om startsidan fallerar.
    private static async Task<HttpResponseMessage> GetWithRetryAsync(HttpClient http, Uri url, CancellationToken ct)
    {
        const int maxAttempts = 3;
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                var resp = await http.GetAsync(url, ct);
                if (attempt == maxAttempts || resp.StatusCode is not (HttpStatusCode.TooManyRequests or HttpStatusCode.BadGateway or HttpStatusCode.ServiceUnavailable or HttpStatusCode.GatewayTimeout))
                    return resp;
                resp.Dispose();
            }
            catch (Exception) when (attempt < maxAttempts && !ct.IsCancellationRequested)
            {
            }
            await Task.Delay(TimeSpan.FromSeconds(2 * attempt), ct);
        }
    }

    private static string BaseHost(string host)
    {
        var parts = host.ToLowerInvariant().Split('.');
        return parts.Length >= 2 ? string.Join('.', parts[^2..]) : host;
    }

    private static int ScoreLink(Uri url, string text)
    {
        var hay = (Uri.UnescapeDataString(url.PathAndQuery) + " " + text).ToLowerInvariant();
        return LinkWords.Where(w => hay.Contains(w.Word)).Sum(w => w.Weight);
    }

    private static int ScorePage(string text)
    {
        var lower = text.ToLowerInvariant();
        var score = 0;
        foreach (var (word, weight) in PageWords)
            score += Math.Min(3, CountOf(lower, word)) * weight;
        if (HasAmounts(lower)) score += 40;
        return score;
    }

    private static int CountOf(string s, string word)
    {
        var count = 0;
        for (var i = s.IndexOf(word, StringComparison.Ordinal); i >= 0; i = s.IndexOf(word, i + word.Length, StringComparison.Ordinal))
            count++;
        return count;
    }
}

internal static class Report
{
    private static readonly string[] SnippetWords =
    [
        "aktivitetsbidrag", "aktivitetsstöd", "sammankomst", "deltagare", "ledare", "kr", "kronor", "år", "minuter", "ansök", "redovis",
    ];

    public static async Task<string> BuildAsync(Kommun kommun, CrawlResult result, AiClient? ai, CancellationToken ct)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"## {kommun.Namn}");
        sb.AppendLine();
        sb.AppendLine($"Webbplats: {kommun.Url}  ");
        sb.AppendLine($"Insamlat: {DateTime.Now:yyyy-MM-dd}, {result.PagesVisited} sidor besökta");
        sb.AppendLine();

        if (result.Hits.Count == 0)
        {
            sb.AppendLine("_Ingen sida om aktivitetsbidrag/LOK-stöd hittades automatiskt._");
            return sb.ToString();
        }

        sb.AppendLine("Källor:");
        foreach (var h in result.Hits)
            sb.AppendLine($"- [{(string.IsNullOrWhiteSpace(h.Title) ? h.Url : h.Title)}]({h.Url}) (poäng {h.Score}{(h.HasAmounts ? ", belopp" : string.Empty)})");
        sb.AppendLine();

        string? summary = null;
        if (ai is not null)
        {
            try
            {
                summary = await ai.SummarizeAsync(kommun.Namn, result.Hits, ct);
            }
            catch (Exception ex)
            {
                sb.AppendLine($"_AI-sammanfattning misslyckades: {ex.Message}_");
                sb.AppendLine();
            }
        }

        if (summary is not null)
        {
            sb.AppendLine(summary.Trim());
        }
        else
        {
            sb.AppendLine("### Utdrag");
            sb.AppendLine();
            foreach (var line in Snippets(result.Hits[0].Text))
                sb.AppendLine($"> {line}  ");
        }

        return sb.ToString();
    }

    private static IEnumerable<string> Snippets(string text)
    {
        var lines = text.Split('\n');
        var keep = new SortedSet<int>();
        for (var i = 0; i < lines.Length; i++)
        {
            var l = lines[i].ToLowerInvariant();
            var isAmount = Regex.IsMatch(l, @"\d\s*(kr|kronor)\b");
            var isTopic = l.Contains("aktivitetsbidrag") || l.Contains("aktivitetsstöd") || l.Contains("sammankomst");
            if (!isAmount && !isTopic) continue;
            for (var j = Math.Max(0, i - 1); j <= Math.Min(lines.Length - 1, i + 2); j++)
                keep.Add(j);
        }
        return keep.Take(150).Select(i => lines[i]).Where(l => SnippetWords.Any(w => l.Contains(w, StringComparison.OrdinalIgnoreCase)) || l.Length < 200);
    }

    public static void WriteIndex(Options options)
    {
        // Sorteras på kommunnamnet i rubriken, inte filnamnet: Slug skriver å som "aa", så "aamaal.md" (Åmål) hamnar annars före Ale.
        var sections = Directory.GetFiles(options.KommunDir, "*.md")
            .Select(f => File.ReadAllText(f).TrimEnd())
            .OrderBy(t => Regex.Match(t, @"^##\s+(.+?)\s*$", RegexOptions.Multiline).Groups[1].Value,
                StringComparer.Create(new System.Globalization.CultureInfo("sv-SE"), true));
        var sb = new StringBuilder();
        sb.AppendLine("# LOK-stöd / aktivitetsbidrag i Sveriges kommuner");
        sb.AppendLine();
        sb.AppendLine("Automatiskt insamlat av `tools/LokBidragCrawler`. Kontrollera alltid uppgifterna mot kommunens egen webbplats.");
        sb.AppendLine();
        foreach (var section in sections)
        {
            sb.AppendLine(section);
            sb.AppendLine();
            sb.AppendLine("---");
            sb.AppendLine();
        }
        TextFile.Write(Path.Combine(options.OutDir, "lok-bidrag.md"), sb.ToString());
    }
}

internal sealed class AiClient
{
    private readonly HttpClient _http;
    private readonly string _apiKey;
    private readonly string? _cacheDir;
    private int _calls;
    private int _cacheHits;

    private AiClient(HttpClient http, string apiKey, string endpoint, string model, int maxParallel, string? cacheDir)
    {
        _http = http;
        _apiKey = apiKey;
        _cacheDir = cacheDir;
        Endpoint = endpoint;
        Model = model;
        MaxParallel = maxParallel;
    }

    public string Endpoint { get; }
    public string Model { get; }
    public int MaxParallel { get; }

    public bool IsOllama { get; private init; }

    public static AiClient? FromEnvironment(HttpClient http, int maxParallel, string? cacheDir)
    {
        var ollamaModel = Environment.GetEnvironmentVariable("OLLAMA_MODEL");
        if (!string.IsNullOrWhiteSpace(ollamaModel))
        {
            var host = Environment.GetEnvironmentVariable("OLLAMA_HOST") ?? "http://localhost:11434";
            var ollamaHttp = new HttpClient { Timeout = TimeSpan.FromMinutes(15) };
            return new AiClient(ollamaHttp, string.Empty, host.TrimEnd('/') + "/api/chat", ollamaModel, maxParallel, cacheDir) { IsOllama = true };
        }

        var key = Environment.GetEnvironmentVariable("AI_API_KEY") ?? Environment.GetEnvironmentVariable("OPENAI_API_KEY");
        if (string.IsNullOrWhiteSpace(key)) return null;
        var endpoint = Environment.GetEnvironmentVariable("AI_ENDPOINT") ?? "https://api.openai.com/v1/chat/completions";
        var model = Environment.GetEnvironmentVariable("AI_MODEL") ?? "gpt-4o-mini";
        return new AiClient(http, key, endpoint, model, maxParallel, cacheDir);
    }

    public void WriteStatistics()
    {
        if (_calls > 0)
            Console.WriteLine(_cacheDir is null
                ? $"AI: {_calls} anrop (utan cache)."
                : $"AI: {_calls} anrop, varav {_cacheHits} från cachen i {_cacheDir} (--no-cache för att fråga om).");
    }

    // Returnerar ett felmeddelande om Ollama inte svarar eller saknar modellen, annars null.
    public async Task<string?> CheckAsync(CancellationToken ct)
    {
        if (!IsOllama) return null;
        var api = Endpoint[..^"chat".Length];
        try
        {
            using var show = await _http.PostAsJsonAsync(api + "show", new { model = Model }, ct);
            if (show.StatusCode != HttpStatusCode.NotFound)
            {
                show.EnsureSuccessStatusCode();
                return null;
            }

            using var tags = JsonDocument.Parse(await _http.GetStringAsync(api + "tags", ct));
            var names = tags.RootElement.GetProperty("models").EnumerateArray().Select(m => m.GetProperty("name").GetString());
            return $"modellen \"{Model}\" (OLLAMA_MODEL) finns inte i Ollama. Installerade: {string.Join(", ", names)}.";
        }
        catch (HttpRequestException ex)
        {
            return $"Ollama svarar inte som väntat på {Endpoint}: {ex.Message}";
        }
    }

    public async Task<string> SummarizeAsync(string kommun, IReadOnlyList<PageHit> hits, CancellationToken ct)
    {
        var context = new StringBuilder();
        foreach (var h in hits)
        {
            context.AppendLine($"=== Källa: {h.Url}");
            context.AppendLine(h.Text.Length > 12000 ? h.Text[..12000] : h.Text);
        }

        var prompt = $"""
            Nedan finns text från {kommun}s webbplats. Sammanfatta reglerna för kommunens aktivitetsbidrag/LOK-stöd
            (lokalt aktivitetsstöd) till ideella föreningar på svenska i markdown, med rubriker på nivå 3.
            Ta med om det finns: belopp per deltagare/sammankomst (per ålder och kön), belopp per ledare, grundbidrag,
            åldersgränser, krav på sammankomst (min/max antal deltagare, minsta längd), antal ledare, ansökningsperioder,
            redovisningssystem (t.ex. DAK, Interbook Go, RBOK) och sista ansökningsdag.
            Skriv exakta belopp som de står. Hitta inte på något; skriv "Uppgift saknas" om något inte framgår.
            Använd vanlig text, inte LaTeX eller matematiska formler (skriv t.ex. "minst 2" eller "≥ 2").
            Om texten inte handlar om aktivitetsbidrag, svara endast "Ingen information om aktivitetsbidrag hittades."

            {context}
            """;

        return await ChatAsync(prompt, ct);
    }

    // Svaren sparas per modell och prompt. Med temperature 0 ger samma underlag samma svar, så oförändrade kommuner
    // behöver inte tolkas om vid --force eller --catalog-only. Råsvaret sparas så att efterbehandlingen kan ändras.
    public async Task<string> ChatAsync(string prompt, CancellationToken ct)
    {
        Interlocked.Increment(ref _calls);
        var cacheFile = _cacheDir is null
            ? null
            : Path.Combine(_cacheDir, Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{Endpoint}\n{Model}\n{prompt}")))[..32] + ".txt");

        string answer;
        if (cacheFile is not null && File.Exists(cacheFile))
        {
            answer = await File.ReadAllTextAsync(cacheFile, ct);
            Interlocked.Increment(ref _cacheHits);
        }
        else
        {
            answer = await SendChatAsync(prompt, ct);
            if (cacheFile is not null)
            {
                Directory.CreateDirectory(_cacheDir!);
                var tmp = $"{cacheFile}.{Guid.NewGuid():N}.tmp";
                await File.WriteAllTextAsync(tmp, answer, ct);
                File.Move(tmp, cacheFile, overwrite: true);
            }
        }

        return PlainText.FromLatex(answer);
    }

    private async Task<string> SendChatAsync(string prompt, CancellationToken ct)
    {
        if (IsOllama)
            return await OllamaChatAsync(prompt, ct);

        using var req = new HttpRequestMessage(HttpMethod.Post, Endpoint)
        {
            Content = JsonContent.Create(new
            {
                model = Model,
                temperature = 0,
                messages = new object[]
                {
                    new { role = "system", content = "Du är en noggrann assistent som extraherar fakta om kommunala föreningsbidrag." },
                    new { role = "user", content = prompt },
                },
            }),
        };
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _apiKey);

        for (var attempt = 0; ; attempt++)
        {
            using var clone = new HttpRequestMessage(req.Method, req.RequestUri) { Content = new StringContent(await req.Content!.ReadAsStringAsync(ct), Encoding.UTF8, "application/json") };
            clone.Headers.Authorization = req.Headers.Authorization;
            using var resp = await _http.SendAsync(clone, ct);
            if ((int)resp.StatusCode == 429 && attempt < 5)
            {
                await Task.Delay(TimeSpan.FromSeconds(10 * (attempt + 1)), ct);
                continue;
            }
            resp.EnsureSuccessStatusCode();
            using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(ct));
            return doc.RootElement.GetProperty("choices")[0].GetProperty("message").GetProperty("content").GetString() ?? string.Empty;
        }
    }

    // Större kontextfönster än standard. Ollama köar själv anrop utöver OLLAMA_NUM_PARALLEL.
    private async Task<string> OllamaChatAsync(string prompt, CancellationToken ct)
    {
        var body = new
        {
            model = Model,
            stream = false,
            think = false,
            options = new { temperature = 0, num_ctx = 16384 },
            messages = new object[]
            {
                new { role = "system", content = "Du är en noggrann assistent som extraherar fakta om kommunala föreningsbidrag." },
                new { role = "user", content = prompt },
            },
        };
        using var resp = await _http.PostAsJsonAsync(Endpoint, body, ct);
        resp.EnsureSuccessStatusCode();
        using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(ct));
        var content = doc.RootElement.GetProperty("message").GetProperty("content").GetString() ?? string.Empty;
        return Regex.Replace(content, @"<think>.*?</think>", string.Empty, RegexOptions.Singleline).Trim();
    }
}
