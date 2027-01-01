using Microsoft.AspNetCore.Mvc;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;
using Skojjt.Core.Authentication;
using Skojjt.Core.Entities;
using Skojjt.Core.Exports;
using Skojjt.Core.Interfaces;
using Skojjt.Core.Services;
using Skojjt.Infrastructure.Exports;
using Skojjt.Web.Controllers;

namespace Skojjt.Web.Tests.Controllers;

[TestClass]
public class ReportsControllerTests
{
    private const int GroupId = 1137;
    private const int SemesterId = 20261;

    // The test troops use the same value for Id and ScoutnetId
    private const int OwnTroopScoutnetId = 1;
    private const int OtherTroopScoutnetId = 2;
    private const int ForeignTroopId = 3;

    [TestMethod]
    public async Task ExportGothenburgCsv_GroupAccessOnly_IsForbidden()
    {
        var (controller, exporter) = CreateController(isMemberRegistrar: false);

        var result = await controller.ExportGothenburgCsv(GroupId, SemesterId);

        Assert.IsInstanceOfType<ForbidResult>(result);
        exporter.VerifyNoOtherCalls();
    }

    [TestMethod]
    public async Task ExportGothenburgCsv_MemberRegistrar_ReturnsFile()
    {
        var (controller, _) = CreateController(isMemberRegistrar: true);

        var result = await controller.ExportGothenburgCsv(GroupId, SemesterId);

        Assert.IsInstanceOfType<FileContentResult>(result);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task ExportDakAll_RequiresMemberRegistrar(bool isMemberRegistrar)
    {
        var (controller, _) = CreateController(isMemberRegistrar);

        var result = await controller.ExportDakAll(GroupId, SemesterId, CancellationToken.None);

        if (isMemberRegistrar)
            Assert.IsInstanceOfType<FileContentResult>(result);
        else
            Assert.IsInstanceOfType<ForbidResult>(result);
    }

    [TestMethod]
    [DataRow("dak")]
    [DataRow("json")]
    [DataRow("excel-gbg")]
    [DataRow("excel-sthlm")]
    public async Task Export_OnlyAllowsAccessibleTroop(string format)
    {
        var (controller, _) = CreateController(isMemberRegistrar: false);

        var own = await controller.Export(format, GroupId, OwnTroopScoutnetId, SemesterId, CancellationToken.None);
        var other = await controller.Export(format, GroupId, OtherTroopScoutnetId, SemesterId, CancellationToken.None);

        Assert.IsInstanceOfType<FileContentResult>(own);
        Assert.IsInstanceOfType<ForbidResult>(other);
    }

    [TestMethod]
    public async Task ExportLagerbidrag_TroopInOwnGroup_ReturnsFile()
    {
        var result = await ExportLagerbidrag(OwnTroopScoutnetId);

        Assert.IsInstanceOfType<FileContentResult>(result);
    }

    [TestMethod]
    public async Task ExportLagerbidrag_TroopInOtherGroup_IsNotFound()
    {
        var result = await ExportLagerbidrag(ForeignTroopId);

        Assert.IsInstanceOfType<NotFoundObjectResult>(result);
    }

    private static Task<IActionResult> ExportLagerbidrag(int troopId)
    {
        var (controller, _) = CreateController(isMemberRegistrar: false);
        return controller.ExportLagerbidragGothenburg(
            GroupId, SemesterId, troopId, "Kontakt", null, null, "Lägerplats",
            new DateOnly(2026, 7, 1), new DateOnly(2026, 7, 5), false, CancellationToken.None);
    }

    private static (ReportsController Controller, Mock<IMembersCsvExporter> Exporter) CreateController(bool isMemberRegistrar)
    {
        var currentUser = new Mock<ICurrentUserService>();
        currentUser.Setup(s => s.HasGroupAccess(GroupId)).Returns(true);
        currentUser.Setup(s => s.IsMemberRegistrar(GroupId)).Returns(isMemberRegistrar);
        currentUser.Setup(s => s.HasTroopAccess(GroupId, OwnTroopScoutnetId)).Returns(true);

        Troop[] allTroops =
        [
            new() { Id = OwnTroopScoutnetId, ScoutnetId = OwnTroopScoutnetId, ScoutGroupId = GroupId },
            new() { Id = OtherTroopScoutnetId, ScoutnetId = OtherTroopScoutnetId, ScoutGroupId = GroupId },
            new() { Id = ForeignTroopId, ScoutnetId = ForeignTroopId, ScoutGroupId = GroupId + 1 },
        ];
        var troops = new Mock<ITroopRepository>();
        troops.Setup(r => r.GetWithMembersAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((int id, CancellationToken _) => allTroops.FirstOrDefault(t => t.Id == id));
        troops.Setup(r => r.GetByScoutnetIdAndSemesterAsync(
                GroupId, It.IsAny<int>(), SemesterId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((int _, int id, int _, CancellationToken _) => allTroops.FirstOrDefault(t => t.ScoutnetId == id));
        troops.Setup(r => r.GetByScoutGroupAndSemesterWithMembersAsync(GroupId, SemesterId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(allTroops.Where(t => t.ScoutGroupId == GroupId).ToList());

        var groups = new Mock<IScoutGroupRepository>();
        groups.Setup(r => r.GetByIdAsync(GroupId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ScoutGroup { Id = GroupId, Name = "Testkåren" });
        var semesters = new Mock<ISemesterRepository>();
        semesters.Setup(r => r.GetByIdAsync(SemesterId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Semester(SemesterId));
        var meetings = new Mock<IMeetingRepository>();
        meetings.Setup(r => r.GetByTroopWithAttendanceAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);

        var file = new ExportResult([1], "export.dat", "application/octet-stream");
        var exportService = new Mock<IAttendanceExportService>();
        exportService.Setup(e => e.GetExporter(It.IsAny<string>())).Returns(Mock.Of<IAttendanceExporter>());
        exportService.Setup(e => e.ExportAsync(
                It.IsAny<string>(), It.IsAny<AttendanceReportData>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(file);
        var lagerbidrag = new Mock<ILagerbidragExporter>();
        lagerbidrag.Setup(e => e.ExportAsync(It.IsAny<LagerbidragInput>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(file);

        var exporter = new Mock<IMembersCsvExporter>();
        exporter.Setup(e => e.ExportAsync(It.IsAny<GothenburgCsvInput>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ExportResult([1], "medlemmar.csv", "text/csv"));

        var controller = new ReportsController(
            exportService.Object,
            lagerbidrag.Object,
            exporter.Object,
            troops.Object,
            groups.Object,
            semesters.Object,
            meetings.Object,
            currentUser.Object);
        return (controller, exporter);
    }
}
