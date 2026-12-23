using Microsoft.VisualStudio.TestTools.UnitTesting;
using Skojjt.Core.Exports.Validation;

namespace Skojjt.Core.Tests.Exports;

[TestClass]
public class AktivitetsbidragSettingsTests
{
    [TestMethod]
    [DataRow("https://www.pitea.se/invanare/fritid-kultur/foreningar/foreningsstod/aktivitetsstod/")]
    [DataRow("http://www.hofors.se/regler.pdf#page=6")]
    public void KallaUrl_HttpUrl_ReturnsUrl(string kalla)
    {
        var settings = CreateSettings(kalla);

        Assert.AreEqual(kalla, settings.KallaUrl);
    }

    [TestMethod]
    [DataRow(null)]
    [DataRow("")]
    [DataRow("javascript:alert(1)")]
    [DataRow("data:text/html,<script>alert(1)</script>")]
    [DataRow("www.pitea.se/aktivitetsstod")]
    [DataRow("/relative/path")]
    public void KallaUrl_NotAbsoluteHttpUrl_ReturnsNull(string? kalla)
    {
        var settings = CreateSettings(kalla);

        Assert.IsNull(settings.KallaUrl);
    }

    [TestMethod]
    public void BeloppForSammankomst_UtanAldersBelopp_ReturnsBeloppPerSammankomst()
    {
        var settings = CreateSettings(null) with { BeloppPerSammankomst = 28 };

        Assert.AreEqual(28m, settings.BeloppForSammankomst([8, 9, 15]));
    }

    [TestMethod]
    [DataRow(new[] { 8, 9, 10, 15, 16 }, 68.0)]
    [DataRow(new[] { 12, 14, 15, 16, 17 }, 85.0)]
    [DataRow(new[] { 10, 11, 15, 16 }, 68.0)]
    [DataRow(new[] { 22, 23, 24 }, 0.0)]
    [DataRow(new[] { 10, 21, 22, 23, 24, 25 }, 0.0)]
    [DataRow(new[] { 10, 11, 21 }, 68.0)]
    [DataRow(new[] { 10, 21 }, 0.0)]
    public void BeloppForSammankomst_AldersBeloppPerSammankomst_UsesMajorityAgeCategory(int[] aldrar, double expected)
    {
        // Upplands Väsby: 68 kr/sammankomst för 7-13 år och 85 kr/sammankomst för 14-20 år; vid lika antal används det lägre beloppet.
        var settings = CreateSettings(null) with
        {
            BeloppPerFlicka = 0,
            BeloppPerPojke = 0,
            AldersBeloppPerSammankomst = [new AldersBelopp(7, 13, 68), new AldersBelopp(14, 20, 85)],
        };

        Assert.AreEqual((decimal)expected, settings.BeloppForSammankomst(aldrar));
        Assert.IsTrue(settings.HarKandaBelopp);
    }

    [TestMethod]
    public void BeloppForSammankomst_AldersBeloppPerSammankomst_AddsToBeloppPerSammankomst()
    {
        var settings = CreateSettings(null) with
        {
            BeloppPerSammankomst = 10,
            AldersBeloppPerSammankomst = [new AldersBelopp(7, 13, 68)],
        };

        Assert.AreEqual(78m, settings.BeloppForSammankomst([8, 9, 10]));
    }

    private static AktivitetsbidragSettings CreateSettings(string? kalla) => new()
    {
        Namn = "Testkommun 2026",
        BeloppPerFlicka = 5,
        BeloppPerPojke = 5,
        MinAlderDeltagare = 7,
        MaxAlderDeltagare = 25,
        MinAntalDeltagare = 3,
        MinSammankomstMinuter = 60,
        Kalla = kalla,
    };
}
