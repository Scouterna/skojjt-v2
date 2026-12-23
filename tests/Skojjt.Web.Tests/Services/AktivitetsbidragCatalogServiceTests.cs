using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Hosting;
using Moq;
using Skojjt.Core.Exports.Validation;
using Skojjt.Web.Services;

namespace Skojjt.Web.Tests.Services;

[TestClass]
public class AktivitetsbidragCatalogServiceTests
{
    [TestMethod]
    public async Task GetAllAsync_BuiltInCatalog_CanBeDeserialized()
    {
        var settings = await LoadBuiltInCatalogAsync();

        Assert.IsNotEmpty(settings);
    }

    [TestMethod]
    public async Task GetAllAsync_BuiltInCatalog_HasOneEntryPerMunicipalityAndYear()
    {
        var settings = await LoadBuiltInCatalogAsync();

        var duplicates = settings
            .GroupBy(s => (s.KommunId, s.Ar))
            .Where(g => g.Count() > 1)
            .Select(g => string.Join(" / ", g.Select(s => s.Namn)))
            .ToList();

        Assert.IsEmpty(duplicates, string.Join(", ", duplicates));
    }

    [TestMethod]
    public async Task GetAllAsync_BuiltInCatalog_HasNoYearlyAmountsAsPerMeetingAmounts()
    {
        var settings = await LoadBuiltInCatalogAsync();

        // Belopp över dessa gränser är i praktiken årliga eller fasta belopp per förening och skulle räknas för varje sammankomst.
        var implausible = settings
            .Where(s => s.BeloppPerSammankomst > 500
                || s.BeloppPerLedare > 200
                || s.BeloppPerFlicka > 200
                || s.BeloppPerPojke > 200
                || s.AldersBelopp.Any(a => a.Belopp > 200))
            .Select(s => s.Namn)
            .ToList();

        Assert.IsEmpty(implausible, string.Join(", ", implausible));
    }

    [TestMethod]
    public async Task GetAllAsync_BuiltInCatalog_DoesNotCountPerMeetingAmountPerParticipant()
    {
        var settings = await LoadBuiltInCatalogAsync();

        // AldersBelopp ersätter BeloppPerFlicka/Pojke i beräkningen, så ett belopp per sammankomst får inte upprepas där.
        var duplicated = settings
            .Where(s => s.BeloppPerSammankomst > 0
                && (s.BeloppPerFlicka == s.BeloppPerSammankomst
                    || s.BeloppPerPojke == s.BeloppPerSammankomst
                    || s.AldersBelopp.Any(a => a.Belopp == s.BeloppPerSammankomst)))
            .Select(s => s.Namn)
            .ToList();

        Assert.IsEmpty(duplicated, string.Join(", ", duplicated));
    }

    // T.ex. Upplands Väsby "68 kr/sammankomst" och Fagersta "75 kr per sammankomst" räknades per deltagare och gav 24 × 85 kr per möte.
    [TestMethod]
    public async Task GetAllAsync_BuiltInCatalog_DoesNotCountAmountDescribedPerMeetingPerParticipant()
    {
        var settings = await LoadBuiltInCatalogAsync();

        var countedPerParticipant = settings
            .Where(s => s.HarKandaBelopp && s.Anmarkning is not null)
            .SelectMany(s => new[] { s.BeloppPerFlicka, s.BeloppPerPojke }
                .Concat(s.AldersBelopp.Select(a => a.Belopp))
                .Where(b => b > 0 && b != s.BeloppPerLedare)
                .Distinct()
                .Where(b => Regex.IsMatch(s.Anmarkning!,
                    $@"(?<![\d,.]){b.ToString("0.##", CultureInfo.InvariantCulture).Replace(".", "[,.]")}(?:[,.]0+)?\s*(?:kr|kronor)\s*(?:/|per)\s*(?:godkänd\s+)?(?:sammankomst|gruppaktivitet|aktivitet\b)(?!\w*\s*(?:och|/|,)\s*(?:per\s+)?deltagar)",
                    RegexOptions.IgnoreCase))
                .Select(b => $"{s.Namn}: {b} kr"))
            .ToList();

        Assert.IsEmpty(countedPerParticipant, string.Join(", ", countedPerParticipant));
    }

    // Källan fylls i av LokBidragCrawler när den hittar kommunens sida, så alla poster har den inte.
    [TestMethod]
    public async Task GetAllAsync_BuiltInCatalog_SourcesAreClickableLinks()
    {
        var settings = await LoadBuiltInCatalogAsync();

        var invalidSources = settings
            .Where(s => !string.IsNullOrWhiteSpace(s.Kalla) && s.KallaUrl is null)
            .Select(s => $"{s.Namn}: {s.Kalla}")
            .ToList();

        Assert.IsTrue(settings.Any(s => s.KallaUrl is not null));
        Assert.IsEmpty(invalidSources, string.Join(", ", invalidSources));
    }

    private static async Task<IReadOnlyList<AktivitetsbidragSettings>> LoadBuiltInCatalogAsync()
    {
        var environment = new Mock<IWebHostEnvironment>();
        environment.Setup(e => e.WebRootPath).Returns(Path.Combine(AppContext.BaseDirectory, "TestData"));

        return await new AktivitetsbidragCatalogService(environment.Object).GetAllAsync();
    }
}
