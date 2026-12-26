using ClosedXML.Excel;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Skojjt.Core.Entities;
using Skojjt.Core.Exports;
using Skojjt.Core.Utilities;
using Skojjt.Infrastructure.Exports;

namespace Skojjt.Infrastructure.Tests.Exports;

[TestClass]
public class ExcelAttendanceCardExporterTests
{
    private static readonly DateOnly FirstMeeting = new(2026, 1, 15);

    // Andra siffran från slutet är jämn för kvinnor och udda för män.
    private static readonly Personnummer Girl2013 = new("201305052382");
    private static readonly Personnummer Boy2012 = new("201203032393");

    [TestMethod]
    public async Task Classic_FillsHeaderPersonsAndAttendance()
    {
        var data = CreateData(meetingCount: 3,
            Member(1, "Anna", "Ek", Girl2013, attends: [0, 2]),
            Member(2, "Bo", "Ask", Boy2012, attends: [1]),
            Member(3, "Lisa", "Ledare", null, attends: [0, 1, 2], isLeader: true));

        using var wb = await Export(new ExcelGothenburgExporter(), data);
        var ws = wb.Worksheet(1);

        Assert.AreEqual(1, wb.Worksheets.Count);
        Assert.AreEqual("120260", ws.Cell("E1").GetString());
        Assert.AreEqual(2026, ws.Cell("I1").GetValue<int>());
        Assert.AreEqual("Testkåren", ws.Cell("C2").GetString());
        Assert.AreEqual("X", ws.Cell("C6").GetString(), "VT markeras på rad 6");
        Assert.AreEqual("Möte 1", ws.Cell("K2").GetString());
        Assert.AreEqual(18, ws.Cell("K7").GetValue<int>());
        Assert.AreEqual(19, ws.Cell("K9").GetValue<int>());
        Assert.AreEqual(1, ws.Cell("K10").GetValue<int>());
        Assert.AreEqual(15, ws.Cell("K11").GetValue<int>());

        // Deltagare i bokstavsordning, ledare sist.
        Assert.AreEqual("Anna Ek", ws.Cell("B13").GetString());
        Assert.AreEqual("K", ws.Cell("H13").GetString());
        Assert.AreEqual("20130505", ws.Cell("J13").GetString());
        Assert.AreEqual("Bo Ask", ws.Cell("B14").GetString());
        Assert.AreEqual("Ledare:", ws.Cell("B15").GetString());
        Assert.AreEqual("Lisa Ledare", ws.Cell("C15").GetString());

        Assert.AreEqual(1, ws.Cell("K13").GetValue<int>());
        Assert.IsTrue(ws.Cell("L13").IsEmpty());
        Assert.AreEqual(1, ws.Cell("M13").GetValue<int>());

        // Mallens formler: deltagartillfällen 7–25 år, pojkar i AU och flickor i AV.
        Assert.AreEqual(2.0, ws.Cell("AV13").Value.GetNumber());
        Assert.AreEqual(0.0, ws.Cell("AU13").Value.GetNumber());
        Assert.AreEqual(1.0, ws.Cell("AU14").Value.GetNumber());
    }

    [TestMethod]
    public async Task Classic_LeavesOutPersonsWithoutAttendance()
    {
        var data = CreateData(meetingCount: 2,
            Member(1, "Anna", "Ek", Girl2013, attends: [0]),
            Member(2, "Bo", "Borta", Boy2012, attends: []));

        using var wb = await Export(new ExcelGothenburgExporter(), data);

        Assert.AreEqual("Anna Ek", wb.Worksheet(1).Cell("B13").GetString());
        Assert.IsTrue(wb.Worksheet(1).Cell("B14").IsEmpty());
    }

    [TestMethod]
    public async Task Classic_SplitsMeetingsOverSeveralSheets()
    {
        var data = CreateData(meetingCount: 40,
            Member(1, "Anna", "Ek", Girl2013, attends: Enumerable.Range(0, 40).ToArray()));

        using var wb = await Export(new ExcelGothenburgExporter(), data);

        Assert.AreEqual(2, wb.Worksheets.Count);
        Assert.AreEqual("120260 (1/2)", wb.Worksheet(1).Cell("E1").GetString());
        Assert.AreEqual("Möte 36", wb.Worksheet(1).Cell("AT2").GetString());
        Assert.AreEqual("Möte 37", wb.Worksheet(2).Cell("K2").GetString());
        Assert.IsTrue(wb.Worksheet(2).Cell("O2").IsEmpty());
        Assert.AreEqual(36.0, wb.Worksheet(1).Cell("AV13").Value.GetNumber());
        Assert.AreEqual(4.0, wb.Worksheet(2).Cell("AV13").Value.GetNumber());
    }

    [TestMethod]
    public async Task Classic_LeavesOutHikesWhenGroupDoesNotCountThem()
    {
        var data = CreateData(meetingCount: 2, includeHikes: false, hikeIndex: 0,
            Member(1, "Anna", "Ek", Girl2013, attends: [0, 1]));

        using var wb = await Export(new ExcelGothenburgExporter(), data);

        Assert.AreEqual("Möte 2", wb.Worksheet(1).Cell("K2").GetString());
        Assert.IsTrue(wb.Worksheet(1).Cell("L2").IsEmpty());
    }

    [TestMethod]
    public async Task Stockholm_UsesSmallTemplateWhenTroopFits()
    {
        var data = CreateData(meetingCount: 24,
            Member(1, "Anna", "Ek", Girl2013, attends: [0, 23]),
            Member(2, "Bo", "Ask", Boy2012, attends: [5]));

        using var wb = await Export(new ExcelStockholmExporter(), data);
        var ws = wb.Worksheet(1);

        Assert.AreEqual(1, wb.Worksheets.Count);
        Assert.AreEqual("Närvarokort Nr 120260", ws.Cell("A1").GetString());
        Assert.AreEqual("VT-26", ws.Cell("D1").GetString());
        Assert.AreEqual(2026, ws.Cell("AJ1").GetValue<int>());
        Assert.AreEqual("Testkåren", ws.Cell("A3").GetString());
        Assert.AreEqual("Spårarna", ws.Cell("C5").GetString());
        Assert.AreEqual("Anna", ws.Cell("B15").GetString());
        Assert.AreEqual("Ek", ws.Cell("C15").GetString());
        Assert.AreEqual("k", ws.Cell("D15").GetString());
        Assert.AreEqual("12345", ws.Cell("E15").GetString());
        Assert.AreEqual(2013, ws.Cell("F15").GetValue<int>());
        Assert.AreEqual("x", ws.Cell("G15").GetString());
        Assert.AreEqual("x", ws.Cell("AD15").GetString());

        // Flicka 13 år: kolumn AG (13–16). Mallen räknade bara G–AA, så mötet i AD kom inte med.
        Assert.AreEqual(2.0, ws.Cell("AG15").Value.GetNumber());
        // Pojke 14 år: kolumn AK (13–16).
        Assert.AreEqual(1.0, ws.Cell("AK16").Value.GetNumber());
    }

    [TestMethod]
    public async Task Stockholm_SumRowCountsAllPersonRows()
    {
        // 35 personer fyller den lilla mallen; mallens summarad räknade bara rad 15–40.
        var members = Enumerable.Range(1, 35)
            .Select(i => Member(i, $"Person{i:D2}", "Test", Boy2012, attends: [0]))
            .ToArray();
        var data = CreateData(meetingCount: 1, members);

        using var wb = await Export(new ExcelStockholmExporter(), data);
        var ws = wb.Worksheet(1);

        Assert.AreEqual(2026, ws.Cell("AJ1").GetValue<int>(), "Ska använda den lilla mallen");
        Assert.AreEqual("Person35", ws.Cell("B49").GetString());
        Assert.AreEqual(35.0, ws.Cell("G50").Value.GetNumber());
    }

    [TestMethod]
    public async Task Stockholm_UsesLargeTemplateForManyMeetings()
    {
        var data = CreateData(meetingCount: 30,
            Member(1, "Anna", "Ek", Girl2013, attends: Enumerable.Range(0, 30).ToArray()));

        using var wb = await Export(new ExcelStockholmExporter(), data);
        var ws = wb.Worksheet(1);

        Assert.AreEqual(1, wb.Worksheets.Count);
        Assert.AreEqual(2026, ws.Cell("AU1").GetValue<int>());
        Assert.AreEqual("Möte 30", ws.Cell("AJ4").GetString());
        Assert.AreEqual(30.0, ws.Cell("AR15").Value.GetNumber());
        Assert.AreEqual(1.0, ws.Cell("AJ62").Value.GetNumber());
    }

    [TestMethod]
    public async Task Stockholm_SplitsPersonsOverSeveralSheetsWhenLargeTemplateIsFull()
    {
        var members = Enumerable.Range(1, 50)
            .Select(i => Member(i, $"Person{i:D2}", "Test", Boy2012, attends: [0]))
            .ToArray();
        var data = CreateData(meetingCount: 1, members);

        using var wb = await Export(new ExcelStockholmExporter(), data);

        Assert.AreEqual(2, wb.Worksheets.Count);
        Assert.AreEqual("Närvarokort Nr 120260 (1/2)", wb.Worksheet(1).Cell("A1").GetString());
        Assert.AreEqual("Person47", wb.Worksheet(1).Cell("B61").GetString());
        Assert.AreEqual("Person48", wb.Worksheet(2).Cell("B15").GetString());
        Assert.AreEqual(47.0, wb.Worksheet(1).Cell("G62").Value.GetNumber());
        Assert.AreEqual(3.0, wb.Worksheet(2).Cell("G62").Value.GetNumber());
    }

    private static async Task<XLWorkbook> Export(IAttendanceExporter exporter, AttendanceReportData data)
    {
        var result = await exporter.ExportAsync(data);
        Assert.AreEqual("Spårarna-VT 2026.xlsx", result.FileName);
        return new XLWorkbook(new MemoryStream(result.Data));
    }

    private static (TroopPersonInfo Person, int[] Attends) Member(
        int id, string firstName, string lastName, Personnummer? pnr, int[] attends, bool isLeader = false) =>
        (new TroopPersonInfo
        {
            Person = new Person
            {
                Id = id,
                FirstName = firstName,
                LastName = lastName,
                PersonalNumber = pnr,
                BirthDate = pnr?.BirthDay ?? new DateOnly(1985, 6, 1),
                ZipCode = "123 45",
            },
            IsLeader = isLeader,
        }, attends);

    private static AttendanceReportData CreateData(int meetingCount, params (TroopPersonInfo Person, int[] Attends)[] members) =>
        CreateData(meetingCount, includeHikes: true, hikeIndex: -1, members);

    private static AttendanceReportData CreateData(
        int meetingCount, bool includeHikes, int hikeIndex, params (TroopPersonInfo Person, int[] Attends)[] members)
    {
        var semester = new Semester(2026, false);
        var meetings = Enumerable.Range(0, meetingCount)
            .Select(i => new MeetingInfo
            {
                Meeting = new Meeting
                {
                    Id = i + 1,
                    Name = $"Möte {i + 1}",
                    MeetingDate = FirstMeeting.AddDays(i),
                    StartTime = new TimeOnly(18, 0),
                    DurationMinutes = 90,
                    IsHike = i == hikeIndex,
                },
                AttendingPersonIds = members.Where(m => m.Attends.Contains(i)).Select(m => m.Person.Person.Id).ToList(),
            })
            .ToList();

        return new AttendanceReportData
        {
            ScoutGroup = new ScoutGroup { Id = 1, Name = "Testkåren" },
            Troop = new Troop { Id = 1, ScoutGroupId = 1, ScoutnetId = 100, Name = "Spårarna", SemesterId = semester.Id },
            Semester = semester,
            DefaultLocation = "Scoutlokalen",
            IncludeHikeMeetings = includeHikes,
            TroopPersons = members.Select(m => m.Person).ToList(),
            Meetings = meetings,
        };
    }
}
