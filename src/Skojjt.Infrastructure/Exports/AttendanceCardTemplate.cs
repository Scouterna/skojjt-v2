using System.Globalization;
using System.Text.RegularExpressions;
using ClosedXML.Excel;
using Skojjt.Core.Exports;

namespace Skojjt.Infrastructure.Exports;

/// <summary>
/// Gemensam logik för närvarokort som fylls i från en Excel-mall (Exports/Templates/*.xlsx).
/// Ett närvarokort har ett fast antal sammankomstkolumner och personrader. Får avdelningen inte plats
/// delas kortet upp på flera blad, ett per kombination av sammankomster och personer.
/// </summary>
internal static partial class AttendanceCardTemplate
{
    public const string ContentType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    private static readonly StringComparer SwedishComparer = StringComparer.Create(CultureInfo.GetCultureInfo("sv-SE"), ignoreCase: true);

    public static XLWorkbook Load(string templateFileName)
    {
        var resourceName = $"Skojjt.Infrastructure.Exports.Templates.{templateFileName}";
        using var resource = typeof(AttendanceCardTemplate).Assembly.GetManifestResourceStream(resourceName)
            ?? throw new InvalidOperationException($"Närvarokortsmallen {templateFileName} saknas i Skojjt.Infrastructure.");
        // ClosedXML läser från källan igen när arbetsboken sparas, så strömmen måste leva lika länge som arbetsboken.
        // En MemoryStream håller inga resurser och behöver inte stängas.
        var stream = new MemoryStream();
        resource.CopyTo(stream);
        stream.Position = 0;
        return new XLWorkbook(stream);
    }

    /// <summary>
    /// Sammankomster som ska med på kortet, i datumordning (hajker bara om kåren räknar dem).
    /// </summary>
    public static List<MeetingInfo> SelectMeetings(AttendanceReportData data) =>
        data.Meetings
            .Where(m => data.IncludeHikeMeetings || !m.Meeting.IsHike)
            .OrderBy(m => m.Meeting.MeetingDate)
            .ThenBy(m => m.Meeting.StartTime)
            .ToList();

    /// <summary>
    /// Personer som deltagit i minst en av sammankomsterna: deltagare först och sedan ledare, i bokstavsordning.
    /// Personer utan närvaro tar bara plats på kortet och ger inget bidrag.
    /// </summary>
    public static List<TroopPersonInfo> SelectPersons(AttendanceReportData data, IReadOnlyCollection<MeetingInfo> meetings)
    {
        var attending = meetings.SelectMany(m => m.AttendingPersonIds).ToHashSet();
        return data.TroopPersons
            .Where(tp => attending.Contains(tp.Person.Id))
            .OrderBy(tp => tp.IsLeader)
            .ThenBy(tp => tp.Person.FirstName, SwedishComparer)
            .ThenBy(tp => tp.Person.LastName, SwedishComparer)
            .ToList();
    }

    /// <summary>
    /// Delar upp kortet i sidor om högst <paramref name="maxMeetings"/> sammankomster och <paramref name="maxPersons"/> personer.
    /// Sidor där ingen av personerna deltagit i någon av sammankomsterna tas bort.
    /// </summary>
    public static List<CardPage> Paginate(
        IReadOnlyList<MeetingInfo> meetings, IReadOnlyList<TroopPersonInfo> persons, int maxMeetings, int maxPersons)
    {
        var meetingChunks = meetings.Count == 0 ? [[]] : meetings.Chunk(maxMeetings).ToList();
        var personChunks = persons.Count == 0 ? [[]] : persons.Chunk(maxPersons).ToList();

        var pages = (from m in meetingChunks
                     from p in personChunks
                     where HasAttendance(m, p)
                     select new CardPage(m, p)).ToList();

        // Ett tomt kort (inga sammankomster eller ingen närvaro) blir ändå ett blad med rubrikerna ifyllda.
        return pages.Count > 0 ? pages : [new CardPage(meetingChunks[0], personChunks[0])];
    }

    private static bool HasAttendance(IReadOnlyList<MeetingInfo> meetings, IReadOnlyList<TroopPersonInfo> persons)
    {
        var ids = persons.Select(p => p.Person.Id).ToHashSet();
        return meetings.Any(m => m.AttendingPersonIds.Any(ids.Contains));
    }

    /// <summary>
    /// Skapar ett blad per sida genom att kopiera mallens blad innan något fylls i.
    /// </summary>
    public static List<IXLWorksheet> CreateSheets(XLWorkbook workbook, int pageCount)
    {
        var template = workbook.Worksheet(1);
        var baseName = template.Name;
        var sheets = new List<IXLWorksheet> { template };
        for (var i = 2; i <= pageCount; i++)
            sheets.Add(template.CopyTo($"{baseName} {i}"));
        if (pageCount > 1)
            template.Name = $"{baseName} 1";
        return sheets;
    }

    /// <summary>
    /// Kortets nummer, samma som i DAK-exporten, med sidnummer när kortet har flera sidor.
    /// </summary>
    public static string CardNumber(AttendanceReportData data, int page, int pageCount)
    {
        var number = (data.Troop.ScoutnetId * 1000 + data.Semester.Id).ToString(CultureInfo.InvariantCulture);
        return pageCount > 1 ? $"{number} ({page}/{pageCount})" : number;
    }

    public static string FileName(AttendanceReportData data) =>
        $"{data.Troop.Name}-{data.Semester.DisplayName}.xlsx";

    public static byte[] Save(XLWorkbook workbook)
    {
        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return stream.ToArray();
    }

    public static int EndHour(Core.Entities.Meeting meeting) =>
        meeting.StartTime.AddMinutes(meeting.DurationMinutes).Hour;

    /// <summary>
    /// Ändrar slutraden i alla områden som börjar på <paramref name="firstRow"/> i kolumnen, t.ex. G15:G40 till G15:G49.
    /// </summary>
    public static void SetColumnRangeEnd(IXLCell cell, int firstRow, int lastRow)
    {
        if (!cell.HasFormula) return;
        cell.FormulaA1 = ColumnRange().Replace(cell.FormulaA1, m =>
            m.Groups["start"].Value == firstRow.ToString(CultureInfo.InvariantCulture) && m.Groups["col1"].Value == m.Groups["col2"].Value
                ? $"{m.Groups["col1"].Value}{firstRow}:{m.Groups["col2"].Value}{lastRow}"
                : m.Value);
    }

    /// <summary>
    /// Ändrar slutkolumnen i radområden som $G15:$AA15 till $G15:$AD15.
    /// </summary>
    public static void SetRowRangeEnd(IXLCell cell, string firstColumn, string lastColumn)
    {
        if (!cell.HasFormula) return;
        cell.FormulaA1 = RowRange().Replace(cell.FormulaA1, m =>
            m.Groups["col1"].Value == firstColumn && m.Groups["row1"].Value == m.Groups["row2"].Value
                ? $"${firstColumn}{m.Groups["row1"].Value}:${lastColumn}{m.Groups["row2"].Value}"
                : m.Value);
    }

    [GeneratedRegex(@"(?<![A-Z$])(?<col1>[A-Z]{1,2})(?<start>\d+):(?<col2>[A-Z]{1,2})(?<end>\d+)")]
    private static partial Regex ColumnRange();

    [GeneratedRegex(@"\$(?<col1>[A-Z]{1,2})(?<row1>\d+):\$(?<col2>[A-Z]{1,2})(?<row2>\d+)")]
    private static partial Regex RowRange();
}

internal sealed record CardPage(IReadOnlyList<MeetingInfo> Meetings, IReadOnlyList<TroopPersonInfo> Persons);
