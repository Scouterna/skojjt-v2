using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Skojjt.Core.Data;

// Sista steget: läser lok-bidrag.md och uppdaterar aktivitetsbidrag.json.
// Befintliga värden skrivs aldrig över; endast saknade fält fylls i och nya kommuner läggs till.
// Undantag: namnet sätts alltid till kommunens officiella namn och året, och posterna sorteras på namnet.
internal static class Catalog
{
    private static readonly string[] NumberFields =
    [
        "beloppPerFlicka", "beloppPerPojke", "beloppPerLedare", "beloppPerSammankomst",
        "maxAntalLedareMedBidrag", "maxDeltagarePerLedare", "minAlderDeltagare", "maxAlderDeltagare",
        "minAlderLedare", "minAntalDeltagare", "minAntalLedare", "minSammankomstMinuter", "maxAntalDeltagare",
    ];

    private const decimal SuspiciousPerParticipant = 25;

    // Högre belopp är i praktiken årliga eller engångsbelopp per förening (t.ex. "fast aktivitetsbidrag 3 000 kr")
    // och skulle annars räknas för varje sammankomst.
    private const decimal MaxPerMeeting = 500;
    private const decimal MaxPerPerson = 200;

    private static readonly string[] Berakningstyper = ["Fast", "Pott", "PottKvartal", "PottTimmar", "Poang"];

    // Fält som AktivitetsbidragSettings kräver. Saknas de i underlaget används vanliga LOK-regler, vilket noteras i anmärkningen.
    private static readonly (string Field, int Value, string Description)[] RequiredDefaults =
    [
        ("minAlderDeltagare", 7, "minsta ålder 7 år"),
        ("maxAlderDeltagare", 25, "högsta ålder 25 år"),
        ("minAntalDeltagare", 3, "minst 3 deltagare"),
        ("minSammankomstMinuter", 45, "minst 45 minuter"),
    ];

    public static async Task UpdateAsync(Options options, AiClient? ai, CancellationToken ct)
    {
        var mdPath = Path.Combine(options.OutDir, "lok-bidrag.md");
        if (!File.Exists(mdPath))
        {
            Console.WriteLine($"Katalog: {mdPath} saknas, hoppar över uppdatering av aktivitetsbidrag.json.");
            return;
        }
        if (!File.Exists(options.CatalogPath))
        {
            Console.WriteLine($"Katalog: {options.CatalogPath} saknas, hoppar över.");
            return;
        }
        if (ai is null)
        {
            Console.WriteLine("Katalog: kräver AI (OLLAMA_MODEL eller AI_API_KEY) för att tolka lok-bidrag.md, hoppar över.");
            return;
        }

        var root = JsonNode.Parse(await File.ReadAllTextAsync(options.CatalogPath, ct))!.AsObject();
        var list = root["kommuner"]!.AsArray();

        foreach (var e in list.OfType<JsonObject>())
        {
            foreach (var problem in ImplausibleAmounts(e))
                Console.WriteLine($"Katalog: OBS! {e["namn"]} har {problem} i katalogen. Det är troligen ett års- eller engångsbelopp; rätta posten för hand.");
            foreach (var problem in AmbiguousAmounts(e))
                Console.WriteLine($"Katalog: OBS! {e["namn"]} har {problem} i katalogen; rätta posten för hand.");
            foreach (var amount in ParticipantAmounts(e).Where(a => IsMemberAmountOnly((string?)e["anmarkning"] ?? string.Empty, a)))
                Console.WriteLine($"Katalog: OBS! {e["namn"]} har {amount} kr per deltagare, men anmärkningen anger det som ett belopp per medlem (grundbidrag); rätta posten för hand.");
            foreach (var amount in ParticipantAmounts(e).Where(a => IsPerMeetingOnly((string?)e["anmarkning"] ?? string.Empty, a)))
                Console.WriteLine($"Katalog: OBS! {e["namn"]} har {amount} kr per deltagare, men anmärkningen anger det per sammankomst; rätta posten för hand.");
        }

        var sections = ParseSections(await File.ReadAllTextAsync(mdPath, ct))
            .Where(s => options.Only.Count == 0 || options.Only.Contains(s.Namn))
            .ToList();

        int added = 0, updated = 0, skipped = 0;
        var candidates = new List<(string Namn, string Text, string Kod)>();
        foreach (var (namn, text) in sections)
        {
            if (text.Contains("Ingen sida om aktivitetsbidrag", StringComparison.OrdinalIgnoreCase)
                || text.Contains("Ingen information om aktivitetsbidrag", StringComparison.OrdinalIgnoreCase)
                || text.Contains("**Fel:**", StringComparison.Ordinal))
            {
                skipped++;
                continue;
            }

            var kod = FindCode(namn);
            if (kod is null)
            {
                Console.WriteLine($"Katalog: okänd kommunkod för {namn}, hoppar över.");
                skipped++;
                continue;
            }
            candidates.Add((namn, text, kod));
        }

        // AI-anropen körs parallellt, men katalogen uppdateras sekventiellt i dokumentordning.
        var results = new JsonObject?[candidates.Count];
        var read = 0;
        await Parallel.ForAsync(0, candidates.Count, new ParallelOptions { MaxDegreeOfParallelism = ai.MaxParallel, CancellationToken = ct }, async (i, token) =>
        {
            var (namn, text, _) = candidates[i];
            try
            {
                results[i] = await ExtractAsync(ai, namn, text, token);
                Console.WriteLine($"Katalog: [{Interlocked.Increment(ref read)}/{candidates.Count}] tolkade {namn}");
            }
            catch (Exception ex) when (!token.IsCancellationRequested)
            {
                Console.WriteLine($"Katalog: [{Interlocked.Increment(ref read)}/{candidates.Count}] AI-tolkning misslyckades för {namn}: {ex.Message}");
            }
        });

        for (var i = 0; i < candidates.Count; i++)
        {
            var (namn, text, kod) = candidates[i];
            var extracted = results[i];
            if (extracted is not null)
            {
                RemoveRfRelativeAmounts(extracted, text, namn);
                RemoveUnstatedAmounts(extracted, text, namn);
                RemovePerHourAmounts(extracted, text, namn);
                RemoveImplausibleAmounts(extracted, namn);
                RemoveMemberAmounts(extracted, $"{text}\n{(string?)extracted["anmarkning"]}", namn);
                MovePerMeetingAmounts(extracted, $"{text}\n{(string?)extracted["anmarkning"]}", namn);
                RemoveDuplicatedAmounts(extracted);
                NormalizeAgeAmounts(extracted, namn);
            }
            // Med --without-amounts får en kommun utan post i katalogen en post med bara reglerna. Skojjt visar den med
            // "Belopp saknas" på sidan Kommunbidrag, men den kan inte väljas i DAK-analysen förrän beloppen fyllts i.
            var rulesOnly = extracted is not null && !HasAmounts(extracted)
                && options.WithoutAmounts && HasRules(extracted)
                && !list.OfType<JsonObject>().Any(e => (string?)e["kommunId"] == kod);
            if (extracted is null || (!HasAmounts(extracted) && !rulesOnly))
            {
                skipped++;
                continue;
            }

            // Källan läggs bara till när sidan gav användbara belopp (eller regler för en ny post). Annars är bästa träffen ofta
            // en översikt över alla bidragstyper (t.ex. Sundsvalls "Bidragstyper") och inte reglerna för aktivitetsbidraget.
            var source = BestSource(text);
            if (source is not null && !rulesOnly)
            {
                foreach (var e in list.OfType<JsonObject>().Where(e => (string?)e["kommunId"] == kod && string.IsNullOrWhiteSpace((string?)e["kalla"])))
                {
                    e["kalla"] = source;
                    updated++;
                    Console.WriteLine($"Katalog: lade till källa för {e["namn"]}");
                }
            }

            var year = ReadInt(extracted["ar"]) ?? CollectedYear(text) ?? DateTime.Now.Year;
            var existing = list.OfType<JsonObject>()
                .Where(e => (string?)e["kommunId"] == kod)
                .OrderByDescending(e => (int?)e["ar"] == year)
                .ThenByDescending(e => (int?)e["ar"] ?? 0)
                .FirstOrDefault();

            if (existing is not null && (int?)existing["ar"] == year)
            {
                if (Merge(existing, extracted))
                {
                    updated++;
                    Console.WriteLine($"Katalog: kompletterade {existing["namn"]}");
                }
                continue;
            }

            var entry = new JsonObject
            {
                ["namn"] = $"{MunicipalityCodes.GetByCode(kod)?.Name ?? namn} {year}",
                ["kommunId"] = kod,
                ["ar"] = year,
                ["berakningstyp"] = Berakningstyper.Contains((string?)extracted["berakningstyp"]) ? (string?)extracted["berakningstyp"] : "Fast",
                ["beloppPerFlicka"] = 0,
                ["beloppPerPojke"] = 0,
            };
            Merge(entry, extracted);
            var assumed = FillRequired(entry);
            var missingAmounts = rulesOnly ? "Belopp saknas i underlaget och behöver fyllas i. " : string.Empty;
            entry["anmarkning"] = $"Automatiskt insamlat {DateTime.Now:yyyy-MM-dd} av LokBidragCrawler – verifiera mot kommunens webbplats. {missingAmounts}{assumed}{(string?)extracted["anmarkning"]}".Trim();
            if (source is not null)
                entry["kalla"] = source;
            list.Add(entry);
            added++;
            Console.WriteLine($"Katalog: lade till {entry["namn"]}{(rulesOnly ? " (utan belopp)" : string.Empty)}");
            if (MaxPerParticipant(entry) is var max and >= SuspiciousPerParticipant)
                Console.WriteLine($"Katalog: OBS! {entry["namn"]} har {max} kr per deltagare. Kontrollera att beloppet inte gäller per sammankomst.");
        }

        NormalizeNames(list);
        SortByName(list);

        var json = root.ToJsonString(new JsonSerializerOptions
        {
            WriteIndented = true,
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        });
        var tmp = options.CatalogPath + ".tmp";
        await TextFile.WriteAsync(tmp, json + "\n", ct);
        File.Move(tmp, options.CatalogPath, overwrite: true);

        Console.WriteLine($"Katalog: {added} nya, {updated} kompletterade, {skipped} hoppade över. Granska ändringarna i {options.CatalogPath} innan pull request.");
    }

    // Namnet är kommunens officiella namn och året, t.ex. "Göteborg 2026" i stället för "Göteborgs kommun 2026".
    // Kortformen går inte att räkna fram ur "Göteborgs kommun" (jfr "Borås stad"), så den hämtas via kommunkoden.
    private static void NormalizeNames(JsonArray list)
    {
        foreach (var e in list.OfType<JsonObject>())
        {
            if (MunicipalityCodes.GetByCode((string?)e["kommunId"] ?? string.Empty) is not { } kommun) continue;
            var ar = (int?)e["ar"];
            var namn = ar is null ? kommun.Name : $"{kommun.Name} {ar}";
            if ((string?)e["namn"] == namn) continue;
            Console.WriteLine($"Katalog: bytte namn på {e["namn"]} till {namn}");
            e["namn"] = namn;
        }
    }

    // Sorterar kommunerna i svensk alfabetisk ordning (å, ä, ö sist), nyaste året först inom samma kommun.
    private static void SortByName(JsonArray list)
    {
        var comparer = StringComparer.Create(CultureInfo.GetCultureInfo("sv-SE"), CompareOptions.IgnoreCase);
        var sorted = list
            .OrderBy(e => Regex.Replace((string?)e?["namn"] ?? string.Empty, @"\s+\d{4}$", string.Empty), comparer)
            .ThenByDescending(e => (int?)e?["ar"] ?? 0)
            .ToList();
        list.Clear();
        foreach (var e in sorted)
            list.Add(e);
    }

    private static IEnumerable<(string Namn, string Text)> ParseSections(string markdown)
    {
        foreach (var part in Regex.Split(markdown, @"^## (?=[^\r\n]+\r?\n\s*Webbplats:)", RegexOptions.Multiline).Skip(1))
        {
            var nl = part.IndexOf('\n');
            if (nl < 0) continue;
            var namn = part[..nl].Trim();
            var text = Regex.Replace(part[(nl + 1)..], @"^---\s*$", string.Empty, RegexOptions.Multiline).Trim();
            yield return (namn, text);
        }
    }

    // Kommunkoderna som redan har en post i katalogen.
    public static HashSet<string> ReadCodes(string catalogPath)
    {
        if (!File.Exists(catalogPath)) return [];
        var root = JsonNode.Parse(File.ReadAllText(catalogPath))!;
        return root["kommuner"]!.AsArray().OfType<JsonObject>()
            .Select(e => (string?)e["kommunId"])
            .OfType<string>()
            .ToHashSet();
    }

    // SKR skriver "Malung-Sälen" med bindestreck, MunicipalityCodes "Malung–Sälen" med tankstreck.
    public static string? FindCode(string namn)
    {
        static string Norm(string s) => Regex.Replace(s.Replace('–', '-'), @"\s+(kommun|stad)$", string.Empty, RegexOptions.IgnoreCase).Trim();
        var n = Norm(namn);
        return MunicipalityCodes.All.FirstOrDefault(m => string.Equals(Norm(m.Name), n, StringComparison.OrdinalIgnoreCase))?.Code;
    }

    // Källan med högst poäng i avsnittets "Källor:"-lista, men en källa med belopp går före. Annars blir källan ofta en
    // översikt som nämner bidraget många gånger, t.ex. Norsjös e-tjänster, medan beloppen står i en bilaga.
    // PDF-länkar har #page=N och öppnas på rätt sida.
    private static string? BestSource(string text) =>
        Regex.Matches(text, @"^- \[[^\r\n]*?\]\((https?://\S+?)\)\s*\(poäng (\d+)(, belopp)?\)", RegexOptions.Multiline)
            .OrderByDescending(m => m.Groups[3].Success)
            .ThenByDescending(m => int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture))
            .Select(m => m.Groups[1].Value)
            .FirstOrDefault();

    private static int? CollectedYear(string text)
    {
        var m = Regex.Match(text, @"Insamlat:\s*(\d{4})");
        return m.Success ? int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture) : null;
    }

    private static bool HasAmounts(JsonObject o) =>
        new[] { "beloppPerFlicka", "beloppPerPojke", "beloppPerLedare", "beloppPerSammankomst" }.Any(f => (ReadDecimal(o[f]) ?? 0) > 0)
        || AgeAmounts(o, "aldersBelopp").Any(a => a > 0)
        || AgeAmounts(o, "aldersBeloppPerSammankomst").Any(a => a > 0);

    // Minsta antal deltagare eller minsta längd ur underlaget, inte bara åldrar (som nästan alla sidor om föreningsbidrag nämner).
    private static bool HasRules(JsonObject o) =>
        (ReadDecimal(o["minAntalDeltagare"]) ?? 0) > 0 || (ReadDecimal(o["minSammankomstMinuter"]) ?? 0) > 0;

    private static List<decimal> AgeAmounts(JsonObject o, string field) =>
        (o[field] as JsonArray ?? []).OfType<JsonObject>().Select(a => ReadDecimal(a["belopp"]) ?? 0).ToList();

    // AI:n anger ibland ett belopp per sammankomst även som belopp per deltagare, vilket skulle räkna det flera gånger.
    private static void RemoveDuplicatedAmounts(JsonObject o)
    {
        var perMeetingAmounts = AgeAmounts(o, "aldersBeloppPerSammankomst").Append(ReadDecimal(o["beloppPerSammankomst"]) ?? 0).Where(a => a > 0).ToList();
        if (perMeetingAmounts.Count == 0) return;
        if (perMeetingAmounts.Contains(ReadDecimal(o["beloppPerFlicka"]) ?? -1) || perMeetingAmounts.Contains(ReadDecimal(o["beloppPerPojke"]) ?? -1))
        {
            o.Remove("beloppPerFlicka");
            o.Remove("beloppPerPojke");
        }
        if (o["aldersBelopp"] is JsonArray ages)
        {
            foreach (var a in ages.OfType<JsonObject>().Where(a => perMeetingAmounts.Contains(ReadDecimal(a["belopp"]) ?? -1)).ToList())
                ages.Remove(a);
            if (ages.Count == 0)
                o.Remove("aldersBelopp");
        }
    }

    // Skojjt använder aldersBelopp i stället för beloppPerFlicka/Pojke när det finns. Ett enda belopp för alla åldrar
    // tillför inget men kan ersätta rätt belopp per deltagare (t.ex. Piteå: 28 kr/sammankomst + 5 kr/deltagare).
    private static void NormalizeAgeAmounts(JsonObject o, string namn)
    {
        if (o["aldersBeloppPerSammankomst"] is JsonArray meetingAges)
        {
            var bands = meetingAges.OfType<JsonObject>().Where(a => ReadDecimal(a["belopp"]) > 0).ToList();
            var meetingAmounts = bands.Select(a => ReadDecimal(a["belopp"])!.Value).Distinct().ToList();
            var bandMin = bands.Select(a => ReadInt(a["minAlder"])).Min();
            var bandMax = bands.Select(a => ReadInt(a["maxAlder"])).Max();
            var minAge = ReadInt(o["minAlderDeltagare"]);
            var maxAge = ReadInt(o["maxAlderDeltagare"]);

            // Ett enda belopp som gäller alla deltagaråldrar är detsamma som beloppPerSammankomst. Täcker det bara en del
            // (t.ex. "68 kr/sammankomst för 7-13 år" när deltagare får vara 7-25 år) behålls det, så att andra grupper inte får beloppet.
            var coversAllAges = (minAge is null || bandMin is null || bandMin <= minAge) && (maxAge is null || bandMax is null || bandMax >= maxAge);
            if (meetingAmounts.Count == 0 || (meetingAmounts.Count == 1 && coversAllAges))
            {
                o.Remove("aldersBeloppPerSammankomst");
                if (meetingAmounts.Count == 1)
                {
                    var current = ReadDecimal(o["beloppPerSammankomst"]) ?? 0;
                    if (current <= 0)
                    {
                        o["beloppPerSammankomst"] = meetingAmounts[0];
                        if (minAge is null && bandMin is { } bmin)
                            o["minAlderDeltagare"] = bmin;
                        if (maxAge is null && bandMax is { } bmax)
                            o["maxAlderDeltagare"] = bmax;
                    }
                    else if (current != meetingAmounts[0])
                    {
                        Console.WriteLine($"Katalog: OBS! {namn}: tog bort aldersBeloppPerSammankomst {meetingAmounts[0]} kr eftersom beloppPerSammankomst redan är {current} kr; kontrollera posten.");
                    }
                }
            }
        }

        if (o["aldersBelopp"] is not JsonArray ages) return;
        var valid = ages.OfType<JsonObject>().Where(a => ReadDecimal(a["belopp"]) > 0).ToList();
        var amounts = valid.Select(a => ReadDecimal(a["belopp"])!.Value).Distinct().ToList();
        if (amounts.Count > 1) return;

        o.Remove("aldersBelopp");
        if (amounts.Count == 0) return;

        if ((ReadDecimal(o["beloppPerFlicka"]) ?? 0) <= 0 && (ReadDecimal(o["beloppPerPojke"]) ?? 0) <= 0)
        {
            o["beloppPerFlicka"] = amounts[0];
            o["beloppPerPojke"] = amounts[0];
        }
        if (o["minAlderDeltagare"] is null && valid.Select(a => ReadInt(a["minAlder"])).Min() is { } min)
            o["minAlderDeltagare"] = min;
        if (o["maxAlderDeltagare"] is null && valid.Select(a => ReadInt(a["maxAlder"])).Max() is { } max)
            o["maxAlderDeltagare"] = max;
    }

    // Kontroller av befintliga poster, som crawlern aldrig skriver över.
    private static List<string> AmbiguousAmounts(JsonObject o)
    {
        var problems = new List<string>();
        var perMeeting = ReadDecimal(o["beloppPerSammankomst"]) ?? 0;
        var ageAmounts = (o["aldersBelopp"] as JsonArray ?? []).OfType<JsonObject>().Select(a => ReadDecimal(a["belopp"]) ?? 0).ToList();
        if (perMeeting > 0 && (ReadDecimal(o["beloppPerFlicka"]) == perMeeting || ReadDecimal(o["beloppPerPojke"]) == perMeeting || ageAmounts.Contains(perMeeting)))
            problems.Add($"{perMeeting} kr både per sammankomst och per deltagare");
        if (ageAmounts.Distinct().Count() == 1 && (ReadDecimal(o["beloppPerFlicka"]) ?? 0) > 0 && ReadDecimal(o["beloppPerFlicka"]) != ageAmounts[0])
            problems.Add($"aldersBelopp {ageAmounts[0]} kr som ersätter beloppPerFlicka {ReadDecimal(o["beloppPerFlicka"])} kr");
        return problems;
    }

    private static List<string> ImplausibleAmounts(JsonObject o)
    {
        var problems = new List<string>();
        if (ReadDecimal(o["beloppPerSammankomst"]) is { } perMeeting && perMeeting > MaxPerMeeting)
            problems.Add($"beloppPerSammankomst {perMeeting} kr");
        foreach (var f in new[] { "beloppPerFlicka", "beloppPerPojke", "beloppPerLedare" })
        {
            if (ReadDecimal(o[f]) is { } v && v > MaxPerPerson)
                problems.Add($"{f} {v} kr");
        }
        if ((o["aldersBelopp"] as JsonArray ?? []).OfType<JsonObject>().Select(a => ReadDecimal(a["belopp"])).Max() is { } age && age > MaxPerPerson)
            problems.Add($"aldersBelopp {age} kr");
        if (AgeAmounts(o, "aldersBeloppPerSammankomst").DefaultIfEmpty().Max() is var meetingAge && meetingAge > MaxPerMeeting)
            problems.Add($"aldersBeloppPerSammankomst {meetingAge} kr");
        return problems;
    }

    // Årliga belopp, grundbidrag och fasta belopp per förening hör inte hemma i belopp per sammankomst eller deltagare.
    private static void RemoveImplausibleAmounts(JsonObject o, string namn)
    {
        var problems = ImplausibleAmounts(o);
        if (problems.Count == 0) return;

        if (ReadDecimal(o["beloppPerSammankomst"]) > MaxPerMeeting)
            o.Remove("beloppPerSammankomst");
        foreach (var f in new[] { "beloppPerFlicka", "beloppPerPojke", "beloppPerLedare" })
        {
            if (ReadDecimal(o[f]) > MaxPerPerson)
                o.Remove(f);
        }
        if (o["aldersBelopp"] is JsonArray ages && ages.OfType<JsonObject>().Any(a => ReadDecimal(a["belopp"]) > MaxPerPerson))
            o.Remove("aldersBelopp");
        if (AgeAmounts(o, "aldersBeloppPerSammankomst").Any(a => a > MaxPerMeeting))
            o.Remove("aldersBeloppPerSammankomst");

        Console.WriteLine($"Katalog: {namn}: tog bort {string.Join(", ", problems)} (troligen års- eller engångsbelopp, inte per sammankomst).");
    }

    private static readonly Regex MemberContext = new("medlem|grundbidrag", RegexOptions.IgnoreCase);
    private static readonly Regex ActivityContext = new("deltagar|sammankomst|tillfälle|aktivitetstillf|närvaro|träning|gruppaktivitet", RegexOptions.IgnoreCase);

    private static IEnumerable<decimal> ParticipantAmounts(JsonObject o) =>
        new[] { ReadDecimal(o["beloppPerFlicka"]), ReadDecimal(o["beloppPerPojke"]) }
            .Concat((o["aldersBelopp"] as JsonArray ?? []).OfType<JsonObject>().Select(a => ReadDecimal(a["belopp"])))
            .Where(a => a > 0)
            .Select(a => a!.Value)
            .Distinct();

    // Sant när beloppet bara nämns som ett belopp per medlem (t.ex. Hofors grundbidrag "30 kronor per medlem 7-25 år"),
    // även om "per år" saknas. Nämns det någon gång ihop med deltagare eller sammankomst räknas det som aktivitetsbidrag.
    private static bool IsMemberAmountOnly(string text, decimal amount)
    {
        var pattern = new Regex($@"(?<![\d,.]){AmountPattern(amount)}\s*(?:kr\b|kronor|:-|sek\b)", RegexOptions.IgnoreCase);
        var hits = Regex.Split(text, @"(?<=[.!?])\s+|\r?\n").Where(s => pattern.IsMatch(s)).ToList();
        return hits.Count > 0 && hits.All(s => MemberContext.IsMatch(s) && !ActivityContext.IsMatch(s));
    }

    private static string AmountPattern(decimal amount) =>
        amount == decimal.Truncate(amount)
            ? ((int)amount).ToString(CultureInfo.InvariantCulture) + @"(?:[,.]0+)?"
            : Regex.Escape(amount.ToString("0.##", CultureInfo.InvariantCulture)).Replace(@"\.", "[,.]") + "0*";

    // "68 kr/sammankomst", "75 kronor per sammankomst", "55 kronor per redovisad och godkänd aktivitet" (Hultsfred) eller
    // "100 kr/aktivitetstillfälle" (Ovanåker), men inte "12 kr per sammankomst och deltagare" eller "per deltagartillfälle".
    private static readonly Regex PerMeetingTail = new(
        @"^\s*(?:/|per)\s*(?:(?:godkänd|ledarledd|redovisad|genomförd|bidragsberättigad)\s+(?:och\s+)?)*(?:sammankomst|gruppaktivitet|träning|aktivitetstillfälle|aktivitet\b)(?!\w*\s*(?:och|/|,)\s*(?:per\s+)?deltagar)",
        RegexOptions.IgnoreCase);
    private static readonly Regex PerMemberTail = new(@"^\s*(?:/|per)\s*(?:\w+\s+){0,2}medlem", RegexOptions.IgnoreCase);

    // Sant när underlaget bara anger beloppet per sammankomst, t.ex. Upplands Väsby "68 kr/sammankomst för medlemmar 7-13 år"
    // eller Fagersta "75 kronor per sammankomst för grupper". Belopp per medlem och ledarbelopp med samma siffra räknas inte.
    private static bool IsPerMeetingOnly(string text, decimal amount)
    {
        var pattern = new Regex($@"(?<![\d,.]){AmountPattern(amount)}\s*(?:kr\b|kronor|:-|sek\b)", RegexOptions.IgnoreCase);
        var perMeeting = 0;
        foreach (Match m in pattern.Matches(text))
        {
            var sentenceStart = text.LastIndexOfAny(['.', '!', '?', '\n'], Math.Max(0, m.Index - 1)) + 1;
            var before = text[sentenceStart..m.Index];
            var tail = text[(m.Index + m.Length)..Math.Min(text.Length, m.Index + m.Length + 80)];
            if (before.Contains("ledar", StringComparison.OrdinalIgnoreCase) || PerMemberTail.IsMatch(tail)) continue;
            if (!PerMeetingTail.IsMatch(tail)) return false;
            perMeeting++;
        }
        return perMeeting > 0;
    }

    // Ett belopp per sammankomst som AI:n angett per deltagare skulle annars multipliceras med antalet deltagare.
    private static void MovePerMeetingAmounts(JsonObject o, string text, string namn)
    {
        var moved = new List<decimal>();
        if (o["aldersBelopp"] is JsonArray ages)
        {
            var meetingAges = ages.OfType<JsonObject>().Where(a => ReadDecimal(a["belopp"]) is { } v && v > 0 && IsPerMeetingOnly(text, v)).ToList();
            if (meetingAges.Count > 0)
            {
                var target = o["aldersBeloppPerSammankomst"] as JsonArray ?? [];
                foreach (var a in meetingAges)
                {
                    ages.Remove(a);
                    target.Add(a);
                    moved.Add(ReadDecimal(a["belopp"])!.Value);
                }
                o["aldersBeloppPerSammankomst"] = target;
                if (ages.Count == 0)
                    o.Remove("aldersBelopp");
            }
        }

        foreach (var f in new[] { "beloppPerFlicka", "beloppPerPojke" })
        {
            if (ReadDecimal(o[f]) is not { } v || v <= 0 || !IsPerMeetingOnly(text, v)) continue;
            o.Remove(f);
            if ((ReadDecimal(o["beloppPerSammankomst"]) ?? 0) <= 0 && o["aldersBeloppPerSammankomst"] is not JsonArray)
                o["beloppPerSammankomst"] = v;
            moved.Add(v);
        }

        if (moved.Count > 0)
            Console.WriteLine($"Katalog: {namn}: flyttade {string.Join(", ", moved.Distinct())} kr från per deltagare till per sammankomst.");
    }

    private static void RemoveMemberAmounts(JsonObject o, string text, string namn)
    {
        var memberAmounts = ParticipantAmounts(o).Where(a => IsMemberAmountOnly(text, a)).ToList();
        if (memberAmounts.Count == 0) return;

        foreach (var f in new[] { "beloppPerFlicka", "beloppPerPojke" })
        {
            if (ReadDecimal(o[f]) is { } v && memberAmounts.Contains(v))
                o.Remove(f);
        }
        if (o["aldersBelopp"] is JsonArray ages)
        {
            foreach (var a in ages.OfType<JsonObject>().Where(a => ReadDecimal(a["belopp"]) is { } v && memberAmounts.Contains(v)).ToList())
                ages.Remove(a);
            if (ages.Count == 0)
                o.Remove("aldersBelopp");
        }
        Console.WriteLine($"Katalog: {namn}: tog bort {string.Join(", ", memberAmounts)} kr per deltagare (belopp per medlem/grundbidrag, inte aktivitetsbidrag).");
    }

    // "50 procent av det belopp som riksidrottsförbundet ... beslutar", "motsvarande 50 % av det statliga LOK-stödet",
    // "samma belopp som RF". Inte "enligt samma principer som det statliga aktivitetsstödet", som inte gäller beloppet.
    private static readonly Regex RfRelativeAmount = new(
        @"(?:procent|%)\s+av\s+[^.\n]{0,120}?(?:riksidrottsförbund|\bRF\b|statliga?\s+(?:lok|lokala|aktivitetsstöd))"
        + @"|samma\s+(?:belopp|nivå|ersättning)\s+som\s+[^.\n]{0,60}?(?:riksidrottsförbund|\bRF\b|statliga?)",
        RegexOptions.IgnoreCase);

    private static bool IsStated(string text, decimal amount) =>
        Regex.IsMatch(text, $@"(?<![\d,.]){AmountPattern(amount)}\s*(?:kr\b|kronor|:-|sek\b)", RegexOptions.IgnoreCase);

    // När kommunen anger stödet som en andel av RF:s statliga LOK-stöd (t.ex. Ockelbo) finns inga egna belopp i underlaget,
    // och AI:n hittar då ibland på eller räknar fram ett (Ockelbo fick 25 kr per deltagare). Belopp som inte står i underlaget
    // tas bort och posten lämnas för manuell tolkning; RF har sedan 2023 inget belopp per sammankomst att räkna från.
    private static void RemoveRfRelativeAmounts(JsonObject o, string text, string namn)
    {
        var match = RfRelativeAmount.Match(text);
        if (!match.Success) return;

        var removed = RemoveUnstated(o, text);
        if (removed.Count > 0)
            Console.WriteLine($"Katalog: OBS! {namn}: tog bort {string.Join(", ", removed)} som inte står i underlaget. "
                + $"Stödet anges i förhållande till RF:s LOK-stöd (\"{match.Value.Trim()}\"); lägg in beloppen för hand.");
    }

    // Ett belopp som inte står i underlaget som "X kr" är påhittat eller framräknat av AI:n, t.ex. poäng eller vikter
    // som kronor (Höör "5 poäng", Huddinge vikt 2,0-5,0), procentsatser (Lerum fick 1 kr) eller gissningar (Ovanåker fick
    // 50 kr per deltagare ur "100 kr/aktivitetstillfälle").
    private static void RemoveUnstatedAmounts(JsonObject o, string text, string namn)
    {
        var removed = RemoveUnstated(o, text);
        if (removed.Count > 0)
            Console.WriteLine($"Katalog: OBS! {namn}: tog bort {string.Join(", ", removed)} som inte står i underlaget; kontrollera posten.");
    }

    private static List<string> RemoveUnstated(JsonObject o, string text)
    {
        var removed = new List<string>();
        foreach (var f in new[] { "beloppPerFlicka", "beloppPerPojke", "beloppPerLedare", "beloppPerSammankomst" })
        {
            if (ReadDecimal(o[f]) is not { } v || v <= 0 || IsStated(text, v)) continue;
            o.Remove(f);
            removed.Add($"{f} {v} kr");
        }
        foreach (var field in new[] { "aldersBelopp", "aldersBeloppPerSammankomst" })
        {
            if (o[field] is not JsonArray ages) continue;
            foreach (var a in ages.OfType<JsonObject>().Where(a => ReadDecimal(a["belopp"]) is { } v && v > 0 && !IsStated(text, v)).ToList())
            {
                ages.Remove(a);
                removed.Add($"{field} {ReadDecimal(a["belopp"])} kr");
            }
            if (ages.Count == 0)
                o.Remove(field);
        }
        return removed;
    }

    // "40 kr/heltimme", "40 kronor per timme", "40 kr i timmen".
    private static readonly Regex PerHourTail = new(@"^\s*(?:/|per|i)\s*(?:hel|påbörjad\s+|klock)?timm", RegexOptions.IgnoreCase);

    // Sant när beloppet bara anges per timme. Katalogen kan inte ange timbelopp, så ett sådant belopp skulle räknas
    // per sammankomst oavsett längd (t.ex. Kumla "Grupp med 3-10 deltagare: 40 kr/heltimme", som AI:n tolkade som åldersband).
    private static bool IsPerHourOnly(string text, decimal amount)
    {
        var pattern = new Regex($@"(?<![\d,.]){AmountPattern(amount)}\s*(?:kr\b|kronor|:-|sek\b)", RegexOptions.IgnoreCase);
        var matches = pattern.Matches(text);
        return matches.Count > 0 && matches.All(m => PerHourTail.IsMatch(text[(m.Index + m.Length)..Math.Min(text.Length, m.Index + m.Length + 40)]));
    }

    private static void RemovePerHourAmounts(JsonObject o, string text, string namn)
    {
        var removed = new List<string>();
        foreach (var f in new[] { "beloppPerFlicka", "beloppPerPojke", "beloppPerLedare", "beloppPerSammankomst" })
        {
            if (ReadDecimal(o[f]) is not { } v || v <= 0 || !IsPerHourOnly(text, v)) continue;
            o.Remove(f);
            removed.Add($"{f} {v} kr");
        }
        foreach (var field in new[] { "aldersBelopp", "aldersBeloppPerSammankomst" })
        {
            if (o[field] is not JsonArray ages) continue;
            // Är ett band ett timbelopp är troligen alla det (och banden kan vara gruppstorlekar, inte åldrar).
            if (!ages.OfType<JsonObject>().Any(a => ReadDecimal(a["belopp"]) is { } v && v > 0 && IsPerHourOnly(text, v))) continue;
            removed.Add($"{field} {string.Join("/", ages.OfType<JsonObject>().Select(a => ReadDecimal(a["belopp"])))} kr");
            o.Remove(field);
        }

        if (removed.Count > 0)
            Console.WriteLine($"Katalog: OBS! {namn}: tog bort {string.Join(", ", removed)} (belopp per timme, kan inte anges i katalogen); lägg in posten för hand.");
    }

    private static decimal MaxPerParticipant(JsonObject o) =>
        new[] { ReadDecimal(o["beloppPerFlicka"]), ReadDecimal(o["beloppPerPojke"]) }
            .Concat((o["aldersBelopp"] as JsonArray ?? []).OfType<JsonObject>().Select(a => ReadDecimal(a["belopp"])))
            .Max() ?? 0;

    private static string FillRequired(JsonObject entry)
    {
        var assumed = new List<string>();
        foreach (var (field, value, description) in RequiredDefaults)
        {
            if (entry[field] is not null) continue;
            entry[field] = value;
            assumed.Add(description);
        }
        return assumed.Count > 0 ? $"Antaget, saknas i underlaget: {string.Join(", ", assumed)}. " : string.Empty;
    }

    private static bool Merge(JsonObject target, JsonObject source)
    {
        // Belopp från olika körningar blandas inte; en nolla kan betyda att kommunen använder en annan typ av belopp.
        // En pott eller poängmodell har inga fasta belopp. AI:n hittar då ofta belopp för andra bidrag på samma sida
        // (Sundsvall fick 150 kr/sammankomst från "Öppet föreningsstöd 150 kronor per timme"), så sådana fylls aldrig i.
        var skipAmounts = HasAmounts(target) || IsPool(target);
        var changed = false;
        foreach (var f in NumberFields)
        {
            if (skipAmounts && f.StartsWith("belopp", StringComparison.Ordinal)) continue;
            var value = ReadDecimal(source[f]);
            if (value is null || value <= 0) continue;
            // AI:n förväxlar ibland "högst 20 deltagare per ledare" med ett tak för hela sammankomsten.
            if (f == "maxAntalDeltagare" && (value == ReadDecimal(target["maxDeltagarePerLedare"]) || value == ReadDecimal(source["maxDeltagarePerLedare"]))) continue;
            var current = ReadDecimal(target[f]);
            if (current is not null && current != 0) continue;
            target[f] = value == decimal.Truncate(value.Value) && !f.StartsWith("belopp", StringComparison.Ordinal)
                ? (int)value.Value
                : value.Value;
            changed = true;
        }

        foreach (var field in new[] { "aldersBelopp", "aldersBeloppPerSammankomst" })
        {
            if (skipAmounts || target[field] is JsonArray || source[field] is not JsonArray ages || ages.Count == 0) continue;
            var arr = new JsonArray();
            foreach (var a in ages.OfType<JsonObject>())
            {
                var belopp = ReadDecimal(a["belopp"]);
                if (belopp is null || belopp <= 0) continue;
                arr.Add(new JsonObject
                {
                    ["minAlder"] = ReadInt(a["minAlder"]) ?? 0,
                    ["maxAlder"] = ReadInt(a["maxAlder"]) ?? 120,
                    ["belopp"] = belopp,
                });
            }
            if (arr.Count > 0)
            {
                target[field] = arr;
                changed = true;
            }
        }

        if (target["systemMottagare"] is null && source["systemMottagare"] is JsonValue sys && !string.IsNullOrWhiteSpace((string?)sys))
        {
            target["systemMottagare"] = (string?)sys;
            changed = true;
        }
        return changed;
    }

    private static bool IsPool(JsonObject o) => (string?)o["berakningstyp"] is { } typ && typ != "Fast";

    private static decimal? ReadDecimal(JsonNode? node)
    {
        if (node is not JsonValue v) return null;
        if (v.TryGetValue<decimal>(out var d)) return d;
        if (v.TryGetValue<double>(out var dbl)) return (decimal)dbl;
        if (v.TryGetValue<string>(out var s)
            && decimal.TryParse(s.Replace(',', '.').Replace(" ", string.Empty), NumberStyles.Number, CultureInfo.InvariantCulture, out var p))
            return p;
        return null;
    }

    private static int? ReadInt(JsonNode? node) => ReadDecimal(node) is { } d ? (int)d : null;

    private static async Task<JsonObject?> ExtractAsync(AiClient ai, string namn, string text, CancellationToken ct)
    {
        // Insamlingsdatum och antal besökta sidor ändras vid varje körning men påverkar inte reglerna; utan dem kan AI-svaret återanvändas.
        text = Regex.Replace(text, @"^Insamlat:[^\n]*\n?", string.Empty, RegexOptions.Multiline);
        var prompt = $$"""
            Nedan finns en sammanfattning av {{namn}}s regler för aktivitetsbidrag/LOK-stöd.
            Extrahera reglerna för vanliga ideella barn- och ungdomsföreningar (inte funktionshinder- eller pensionärsföreningar)
            och svara ENDAST med ett JSON-objekt enligt detta schema. Använd null för allt som inte uttryckligen står i texten.
            Hitta inte på värden. Belopp i kronor som decimaltal med punkt.
            Ett belopp per aktivitet, sammankomst, träning eller grupp är INTE ett belopp per deltagare: ange det endast i beloppPerSammankomst.
            Ett fast belopp per ledarledd sammankomst är också ett belopp per sammankomst, inte per ledare.
            Om beloppet per sammankomst beror på gruppens ålder (t.ex. "68 kr/sammankomst för 7-13 år och 85 kr/sammankomst för 14-20 år"):
            ange det i aldersBeloppPerSammankomst och sätt aldersBelopp, beloppPerFlicka och beloppPerPojke till null.
            Ett belopp per närvaromarkering, deltagartillfälle eller deltagare ÄR ett belopp per deltagare: ange det i beloppPerFlicka och beloppPerPojke.
            Finns både ett belopp per sammankomst och ett per deltagare (t.ex. "28 kr per sammankomst samt 5 kr per deltagare"): ange båda,
            28 i beloppPerSammankomst och 5 i beloppPerFlicka och beloppPerPojke. Upprepa aldrig beloppet per sammankomst i deltagarfälten.
            aldersBelopp används bara när beloppet per deltagare skiljer sig mellan åldersgrupper. Gäller samma belopp alla åldrar (t.ex. "för deltagare 7–25 år")
            ska aldersBelopp vara null och åldrarna anges i minAlderDeltagare och maxAlderDeltagare.

            Ett högsta antal deltagare per ledare anges i maxDeltagarePerLedare, inte i maxAntalDeltagare.
            Årliga belopp per medlem är inte aktivitetsbidrag och ska inte anges.
            Belopp per medlem (grundbidrag, medlemsbidrag) är aldrig belopp per deltagare, även om "per år" inte står: ange dem inte, nämn dem bara i anmarkning.
            Saknas belopp per sammankomst eller deltagare (t.ex. "kan prioritera åldersgrupper inom ramen för anslag"): lämna alla beloppsfält null.
            Fasta belopp per förening, per år, per termin eller per ansökan (t.ex. "fast aktivitetsbidrag", grundbidrag, startbidrag eller
            ett belopp "som föreningen får med automatik") är INTE belopp per sammankomst: ange dem inte i något beloppsfält, nämn dem bara i anmarkning.
            {
              "ar": heltal (år reglerna gäller) eller null,
              "berakningstyp": "Fast" (fasta belopp), "Pott" (rörlig pott per termin), "PottKvartal", "PottTimmar" eller "Poang",
              "beloppPerFlicka": belopp per flicka/deltagare och sammankomst (samma som pojke om ej könsuppdelat),
              "beloppPerPojke": belopp per pojke/deltagare och sammankomst,
              "aldersBelopp": [ { "minAlder": int, "maxAlder": int, "belopp": decimal } ] endast om beloppet per deltagare skiljer sig mellan åldrar, annars null,
              "beloppPerLedare": belopp per ledare och sammankomst,
              "beloppPerSammankomst": belopp per godkänd sammankomst (oberoende av antal deltagare),
              "aldersBeloppPerSammankomst": [ { "minAlder": int, "maxAlder": int, "belopp": decimal } ] belopp per sammankomst som beror på gruppens ålder, annars null,
              "maxAntalLedareMedBidrag": int,
              "maxDeltagarePerLedare": int,
              "minAlderDeltagare": int,
              "maxAlderDeltagare": int,
              "minAlderLedare": int (lägsta ålder för ansvarig ledare, t.ex. "ledaren ska ha fyllt 15 år" ger 15),
              "minAntalDeltagare": int,
              "minAntalLedare": int,
              "minSammankomstMinuter": int,
              "maxAntalDeltagare": int,
              "systemMottagare": redovisningssystem (t.ex. "Interbook Go", "Rbok") eller null,
              "anmarkning": kort svensk kommentar (max 200 tecken) eller null
            }

            {{(text.Length > 12000 ? text[..12000] : text)}}
            """;

        var answer = await ai.ChatAsync(prompt, ct);
        var m = Regex.Match(answer, @"\{.*\}", RegexOptions.Singleline);
        if (!m.Success) return null;
        try
        {
            return JsonNode.Parse(m.Value) as JsonObject;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
