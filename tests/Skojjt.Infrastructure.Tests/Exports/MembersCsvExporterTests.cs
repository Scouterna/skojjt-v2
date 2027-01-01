using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;
using Skojjt.Core.Entities;
using Skojjt.Core.Exports;
using Skojjt.Core.Interfaces;
using Skojjt.Core.Utilities;
using Skojjt.Infrastructure.Exports;

namespace Skojjt.Infrastructure.Tests.Exports;

[TestClass]
public class MembersCsvExporterTests
{
    private const int GroupId = 1;
    private const int SpringTroopId = 10;
    private const int AutumnTroopId = 11;

    [TestMethod]
    public async Task ExportAsync_Year_WritesColumnsExpectedByGothenburg()
    {
        // 5 meetings per semester reaches the yearly minimum of 10
        var lines = await ExportLines(useSemesterMinimum: false, springMeetings: 5, autumnMeetings: 5);

        Assert.HasCount(2, lines);
        Assert.AreEqual("Förnamn;Efternamn;Personnummer;Har funktionsnedsättning", lines[0]);
        Assert.AreEqual("Anna;Scout;201212121212;Nej", lines[1]);
    }

    [TestMethod]
    public async Task ExportAsync_Year_ExcludesMembersBelowMinimum()
    {
        var lines = await ExportLines(useSemesterMinimum: false, springMeetings: 5, autumnMeetings: 4);

        Assert.HasCount(1, lines);
    }

    [TestMethod]
    public async Task ExportAsync_Semester_OnlyCountsSelectedSemester()
    {
        var included = await ExportLines(useSemesterMinimum: true, springMeetings: 5, autumnMeetings: 0);
        var excluded = await ExportLines(useSemesterMinimum: true, springMeetings: 4, autumnMeetings: 5);

        Assert.HasCount(2, included);
        Assert.HasCount(1, excluded);
    }

    private static async Task<string[]> ExportLines(bool useSemesterMinimum, int springMeetings, int autumnMeetings)
    {
        var spring = new Semester(2026, false);
        var autumn = new Semester(2026, true);
        var person = new Person
        {
            Id = 100,
            FirstName = "Anna",
            LastName = "Scout",
            PersonalNumber = new Personnummer("20121212-1212"),
        };

        var groups = new Mock<IScoutGroupRepository>();
        groups.Setup(r => r.GetByIdAsync(GroupId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ScoutGroup { Id = GroupId, Name = "Testkåren" });

        var semesters = new Mock<ISemesterRepository>();
        semesters.Setup(r => r.GetByIdAsync(spring.Id, It.IsAny<CancellationToken>())).ReturnsAsync(spring);

        var troops = new Mock<ITroopRepository>();
        troops.Setup(r => r.GetByScoutGroupAndSemesterAsync(GroupId, spring.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync([new Troop { Id = SpringTroopId }]);
        troops.Setup(r => r.GetByScoutGroupAndSemesterAsync(GroupId, autumn.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync([new Troop { Id = AutumnTroopId }]);

        var meetings = new Mock<IMeetingRepository>();
        SetupMeetings(meetings, SpringTroopId, new DateOnly(2026, 2, 1), springMeetings, person.Id);
        SetupMeetings(meetings, AutumnTroopId, new DateOnly(2026, 9, 1), autumnMeetings, person.Id);

        var persons = new Mock<IPersonRepository>();
        persons.Setup(r => r.GetByScoutGroupAsync(GroupId, It.IsAny<CancellationToken>())).ReturnsAsync([person]);

        var exporter = new MembersCsvExporter(
            groups.Object, semesters.Object, troops.Object, persons.Object, meetings.Object);
        var result = await exporter.ExportAsync(new GothenburgCsvInput
        {
            ScoutGroupId = GroupId,
            SemesterId = spring.Id,
            UseSemesterMinimum = useSemesterMinimum,
        });

        return Encoding.UTF8.GetString(result.Data)
            .TrimStart('\ufeff')
            .Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries);
    }

    private static void SetupMeetings(
        Mock<IMeetingRepository> repository, int troopId, DateOnly firstDate, int count, int personId)
    {
        var meetings = Enumerable.Range(0, count)
            .Select(i => new Meeting
            {
                TroopId = troopId,
                MeetingDate = firstDate.AddDays(7 * i),
                Attendances = [new MeetingAttendance { PersonId = personId }],
            })
            .ToList();

        repository.Setup(r => r.GetByTroopAndDateRangeAsync(
                troopId, It.IsAny<DateOnly>(), It.IsAny<DateOnly>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(meetings);
    }
}
