using ClosedXML.Excel;
using Skojjt.Core.Entities;
using Skojjt.Core.Exports;

namespace Skojjt.Infrastructure.Exports;

/// <summary>
/// Fyller i det klassiska närvarokortet för gruppaktiviteter (Exports/Templates/narvarokort.xlsx, från Skojjt v1).
/// Kortet har samma uppställning som de närvarokort många kommuner använder för lokalt aktivitetsstöd:
/// sammankomster som kolumner, deltagare och ledare som rader, och formler som summerar deltagartillfällen 7–25 år per kön.
/// </summary>
public class ExcelGothenburgExporter : IAttendanceExporter
{
    private const string Template = "narvarokort.xlsx";
    private const int FirstPersonRow = 13;
    private const int MaxPersons = 64;          // rad 13–76
    private const int FirstMeetingColumn = 11;  // K
    private const int MaxMeetings = 36;         // K–AT

    public string ExporterId => "excel-gbg";
    public string DisplayName => "Närvarokort (Excel)";

    public Task<ExportResult> ExportAsync(AttendanceReportData data, CancellationToken cancellationToken = default)
    {
        var meetings = AttendanceCardTemplate.SelectMeetings(data);
        var persons = AttendanceCardTemplate.SelectPersons(data, meetings);
        var pages = AttendanceCardTemplate.Paginate(meetings, persons, MaxMeetings, MaxPersons);

        using var workbook = AttendanceCardTemplate.Load(Template);
        var sheets = AttendanceCardTemplate.CreateSheets(workbook, pages.Count);
        for (var i = 0; i < pages.Count; i++)
            FillSheet(sheets[i], data, pages[i], AttendanceCardTemplate.CardNumber(data, i + 1, pages.Count));

        return Task.FromResult(new ExportResult(
            AttendanceCardTemplate.Save(workbook),
            AttendanceCardTemplate.FileName(data),
            AttendanceCardTemplate.ContentType));
    }

    private static void FillSheet(IXLWorksheet ws, AttendanceReportData data, CardPage page, string cardNumber)
    {
        ws.Cell("E1").Value = cardNumber;
        ws.Cell("I1").Value = data.Semester.Year;   // Formlerna räknar ålder som I1 minus födelseår.
        ws.Cell("C2").Value = data.ScoutGroup.Name;
        ws.Cell("C3").Value = $"Scouting, {data.Troop.Name}";
        ws.Cell("C4").Value = data.DefaultLocation;
        ws.Cell(data.Semester.IsAutumn ? "C7" : "C6").Value = "X";

        for (var i = 0; i < page.Meetings.Count; i++)
        {
            var meeting = page.Meetings[i].Meeting;
            var col = FirstMeetingColumn + i;
            ws.Cell(2, col).Value = meeting.Name;   // K2:K6 osv. är sammanslagna och skrivs lodrätt.
            ws.Cell(7, col).Value = meeting.StartTime.Hour;
            ws.Cell(9, col).Value = AttendanceCardTemplate.EndHour(meeting);
            ws.Cell(10, col).Value = meeting.MeetingDate.Month;
            ws.Cell(11, col).Value = meeting.MeetingDate.Day;
        }

        for (var i = 0; i < page.Persons.Count; i++)
        {
            var tp = page.Persons[i];
            var person = tp.Person;
            var row = FirstPersonRow + i;

            if (tp.IsLeader)
            {
                ws.Cell(row, 2).Value = "Ledare:";
                ws.Cell(row, 3).Value = person.FullName;
            }
            else
            {
                ws.Cell(row, 2).Value = person.FullName;
            }

            // Formlerna i AU/AV jämför med "M" och "K".
            ws.Cell(row, 8).Value = Gender(person);
            ws.Cell(row, 9).Value = person.ZipCode ?? string.Empty;
            // Födelsedata som ÅÅÅÅMMDD; formlerna tar de fyra första tecknen som födelseår.
            ws.Cell(row, 10).Value = BirthDate(person);

            for (var j = 0; j < page.Meetings.Count; j++)
            {
                if (page.Meetings[j].AttendingPersonIds.Contains(person.Id))
                    ws.Cell(row, FirstMeetingColumn + j).Value = 1;
            }
        }
    }

    private static string Gender(Person person) => person.PersonalNumber switch
    {
        null => string.Empty,
        { IsFemale: true } => "K",
        _ => "M",
    };

    private static string BirthDate(Person person) =>
        (person.PersonalNumber?.BirthDay ?? person.BirthDate)?.ToString("yyyyMMdd") ?? string.Empty;
}
