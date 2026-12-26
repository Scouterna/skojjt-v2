using ClosedXML.Excel;
using Skojjt.Core.Entities;
using Skojjt.Core.Exports;

namespace Skojjt.Infrastructure.Exports;

/// <summary>
/// Fyller i Stockholms närvarokort för kommunalt medlemsaktivitetsbidrag och statligt lokalt aktivitetsstöd
/// (Exports/Templates/narvarokort_sthlm.xlsx och narvarokort_sthlm_big.xlsx, från Skojjt v1).
/// Den lilla mallen används när avdelningen får plats på ett kort, annars den stora, uppdelad på flera blad vid behov.
/// </summary>
public class ExcelStockholmExporter : IAttendanceExporter
{
    private const int FirstPersonRow = 15;
    private const int FirstMeetingColumn = 7; // G

    // Kapaciteten räknad ur mallarna: sammankomstkolumnerna börjar i G och personraderna slutar före summaraden.
    private static readonly Layout Small = new("narvarokort_sthlm.xlsx", MaxMeetings: 24, MaxPersons: 35, YearCell: "AJ1");
    private static readonly Layout Large = new("narvarokort_sthlm_big.xlsx", MaxMeetings: 35, MaxPersons: 47, YearCell: "AU1");

    public string ExporterId => "excel-sthlm";
    public string DisplayName => "Närvarokort Stockholm (Excel)";

    public Task<ExportResult> ExportAsync(AttendanceReportData data, CancellationToken cancellationToken = default)
    {
        var meetings = AttendanceCardTemplate.SelectMeetings(data);
        var persons = AttendanceCardTemplate.SelectPersons(data, meetings);
        var layout = meetings.Count <= Small.MaxMeetings && persons.Count <= Small.MaxPersons ? Small : Large;
        var pages = AttendanceCardTemplate.Paginate(meetings, persons, layout.MaxMeetings, layout.MaxPersons);

        using var workbook = AttendanceCardTemplate.Load(layout.Template);
        var sheets = AttendanceCardTemplate.CreateSheets(workbook, pages.Count);
        for (var i = 0; i < pages.Count; i++)
        {
            RepairFormulas(sheets[i], layout);
            FillSheet(sheets[i], data, layout, pages[i], AttendanceCardTemplate.CardNumber(data, i + 1, pages.Count));
        }

        return Task.FromResult(new ExportResult(
            AttendanceCardTemplate.Save(workbook),
            AttendanceCardTemplate.FileName(data),
            AttendanceCardTemplate.ContentType));
    }

    private static void FillSheet(IXLWorksheet ws, AttendanceReportData data, Layout layout, CardPage page, string cardNumber)
    {
        ws.Cell("A1").Value = $"Närvarokort Nr {cardNumber}";
        ws.Cell("D1").Value = $"{(data.Semester.IsAutumn ? "HT" : "VT")}-{data.Semester.Year % 100:D2}";
        ws.Cell(layout.YearCell).Value = data.Semester.Year;  // Formlerna räknar ålder som året minus födelseåret.
        ws.Cell("A3").Value = data.ScoutGroup.Name;
        ws.Cell("A5").Value = "Scouting";
        ws.Cell("C5").Value = data.Troop.Name;
        ws.Cell("A7").Value = data.DefaultLocation;

        for (var i = 0; i < page.Meetings.Count; i++)
        {
            var meeting = page.Meetings[i].Meeting;
            var col = FirstMeetingColumn + i;
            ws.Cell(4, col).Value = meeting.Name;
            ws.Cell(10, col).Value = meeting.StartTime.Hour;
            ws.Cell(11, col).Value = AttendanceCardTemplate.EndHour(meeting);
            ws.Cell(12, col).Value = meeting.MeetingDate.Month;
            ws.Cell(13, col).Value = meeting.MeetingDate.Day;
        }

        for (var i = 0; i < page.Persons.Count; i++)
        {
            var person = page.Persons[i].Person;
            var row = FirstPersonRow + i;

            ws.Cell(row, 2).Value = person.FirstName;
            ws.Cell(row, 3).Value = person.LastName;
            ws.Cell(row, 4).Value = Gender(person);
            ws.Cell(row, 5).Value = (person.ZipCode ?? string.Empty).Replace(" ", string.Empty);
            // Födelseåret måste vara ett tal, eftersom formlerna räknar året minus födelseåret.
            if (BirthYear(person) is { } year)
                ws.Cell(row, 6).Value = year;

            for (var j = 0; j < page.Meetings.Count; j++)
            {
                if (page.Meetings[j].AttendingPersonIds.Contains(person.Id))
                    ws.Cell(row, FirstMeetingColumn + j).Value = "x";
            }
        }
    }

    /// <summary>
    /// Mallarna från v1 räknar inte alla rader och kolumner: i den lilla mallen räknar varje person bara
    /// sammankomsterna G–AA (av G–AD), och i båda mallarna räknar summaraden för sammankomsterna bara rad 15–40.
    /// </summary>
    private static void RepairFormulas(IXLWorksheet ws, Layout layout)
    {
        var lastPersonRow = FirstPersonRow + layout.MaxPersons - 1;
        var lastMeetingColumn = XLHelper.GetColumnLetterFromNumber(FirstMeetingColumn + layout.MaxMeetings - 1);
        var firstMeetingColumn = XLHelper.GetColumnLetterFromNumber(FirstMeetingColumn);

        foreach (var cell in ws.Range(FirstPersonRow, 1, lastPersonRow, ws.LastColumnUsed()!.ColumnNumber()).CellsUsed(c => c.HasFormula))
            AttendanceCardTemplate.SetRowRangeEnd(cell, firstMeetingColumn, lastMeetingColumn);

        foreach (var cell in ws.Row(lastPersonRow + 1).CellsUsed(c => c.HasFormula))
            AttendanceCardTemplate.SetColumnRangeEnd(cell, FirstPersonRow, lastPersonRow);
    }

    private static string Gender(Person person) => person.PersonalNumber switch
    {
        null => string.Empty,
        { IsFemale: true } => "k",
        _ => "m",
    };

    private static int? BirthYear(Person person) => person.PersonalNumber?.Year ?? person.BirthDate?.Year;

    private sealed record Layout(string Template, int MaxMeetings, int MaxPersons, string YearCell);
}
