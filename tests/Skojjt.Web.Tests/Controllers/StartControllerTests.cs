using Microsoft.AspNetCore.Mvc;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;
using Skojjt.Core.Authentication;
using Skojjt.Core.Entities;
using Skojjt.Core.Interfaces;
using Skojjt.Web.Controllers;

namespace Skojjt.Web.Tests.Controllers;

[TestClass]
public class StartControllerTests
{
    private const int GroupId = 1137;
    private const int TroopScoutnetId = 4711;

    private Mock<ICurrentUserService> _currentUserService = null!;
    private Mock<IAdminModeService> _adminModeService = null!;
    private Mock<IScoutGroupRepository> _scoutGroupRepository = null!;
    private Mock<ISemesterRepository> _semesterRepository = null!;
    private Mock<ITroopRepository> _troopRepository = null!;

    private static readonly Semester CurrentSemester = Semester.GetCurrentSemester();
    private static readonly Semester PreviousSemester = CurrentSemester.IsAutumn
        ? new Semester(CurrentSemester.Year, isAutumn: false)
        : new Semester(CurrentSemester.Year - 1, isAutumn: true);
    private static readonly Semester NextSemester = CurrentSemester.IsAutumn
        ? new Semester(CurrentSemester.Year + 1, isAutumn: false)
        : new Semester(CurrentSemester.Year, isAutumn: true);

    [TestInitialize]
    public void Setup()
    {
        _currentUserService = new Mock<ICurrentUserService>();
        _adminModeService = new Mock<IAdminModeService>();
        _scoutGroupRepository = new Mock<IScoutGroupRepository>();
        _semesterRepository = new Mock<ISemesterRepository>();
        _troopRepository = new Mock<ITroopRepository>();
    }

    private StartController CreateController() => new(
        _currentUserService.Object,
        _adminModeService.Object,
        _scoutGroupRepository.Object,
        _semesterRepository.Object,
        _troopRepository.Object);

    private void SetupUser(int[] groupIds, int[] troopIds, bool isMemberRegistrar = false, bool isAdmin = false)
    {
        _currentUserService.Setup(s => s.GetCurrentUser()).Returns(new ScoutIdClaims
        {
            Uid = "1",
            Email = "test@example.com",
            DisplayName = "Test User",
            IsAdmin = isAdmin,
            AccessibleGroupIds = [.. groupIds],
            AccessibleTroopScoutnetIds = [.. troopIds],
            MemberRegistrarGroups = isMemberRegistrar ? [.. groupIds] : [],
        });
        _currentUserService.Setup(s => s.GetAccessibleGroupIds()).Returns(groupIds);
        _currentUserService.Setup(s => s.GetAccessibleTroopIds()).Returns(new HashSet<int>(troopIds));
        _currentUserService.Setup(s => s.IsMemberRegistrar(It.IsAny<int>())).Returns(isMemberRegistrar);
    }

    private void SetupSemesters(params Semester[] semesters)
    {
        _semesterRepository
            .Setup(r => r.GetByScoutGroupAsync(GroupId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(semesters);
    }

    private void SetupTroop(int semesterId)
    {
        _troopRepository
            .Setup(r => r.GetByScoutnetIdAndSemesterAsync(GroupId, TroopScoutnetId, semesterId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Troop { ScoutnetId = TroopScoutnetId, ScoutGroupId = GroupId, SemesterId = semesterId });
    }

    private async Task<string> GetRedirectUrl()
    {
        var result = await CreateController().Index(CancellationToken.None);
        Assert.IsInstanceOfType(result, typeof(LocalRedirectResult));
        return ((LocalRedirectResult)result).Url;
    }

    [TestMethod]
    public async Task Index_NotAuthenticated_RedirectsHome()
    {
        Assert.AreEqual("/", await GetRedirectUrl());
    }

    [TestMethod]
    public async Task Index_SeveralGroups_RedirectsHome()
    {
        SetupUser(groupIds: [GroupId, 42], troopIds: []);

        Assert.AreEqual("/", await GetRedirectUrl());
    }

    [TestMethod]
    public async Task Index_AdminInAdminMode_RedirectsHome()
    {
        SetupUser(groupIds: [GroupId], troopIds: [], isAdmin: true);
        _adminModeService.Setup(s => s.IsAdminModeActive).Returns(true);

        Assert.AreEqual("/", await GetRedirectUrl());
    }

    [TestMethod]
    public async Task Index_AdminNotInAdminMode_TreatedAsRegularUser()
    {
        SetupUser(groupIds: [GroupId], troopIds: [], isAdmin: true);
        SetupSemesters(CurrentSemester);

        Assert.AreEqual($"/sk/{GroupId}/t/{CurrentSemester.Id}", await GetRedirectUrl());
    }

    [TestMethod]
    public async Task Index_OneGroup_RedirectsToCurrentSemester()
    {
        SetupUser(groupIds: [GroupId], troopIds: []);
        SetupSemesters(CurrentSemester, PreviousSemester);

        Assert.AreEqual($"/sk/{GroupId}/t/{CurrentSemester.Id}", await GetRedirectUrl());
    }

    [TestMethod]
    public async Task Index_NoTroopsInCurrentSemester_RedirectsToLatestSemesterWithTroops()
    {
        SetupUser(groupIds: [GroupId], troopIds: []);
        SetupSemesters(PreviousSemester);

        Assert.AreEqual($"/sk/{GroupId}/t/{PreviousSemester.Id}", await GetRedirectUrl());
    }

    [TestMethod]
    public async Task Index_FutureSemesterExists_IgnoresIt()
    {
        SetupUser(groupIds: [GroupId], troopIds: []);
        SetupSemesters(NextSemester, CurrentSemester);

        Assert.AreEqual($"/sk/{GroupId}/t/{CurrentSemester.Id}", await GetRedirectUrl());
    }

    [TestMethod]
    public async Task Index_GroupWithoutSemesters_RedirectsToGroup()
    {
        SetupUser(groupIds: [GroupId], troopIds: []);
        SetupSemesters();
        _scoutGroupRepository.Setup(r => r.ExistsAsync(GroupId, It.IsAny<CancellationToken>())).ReturnsAsync(true);

        Assert.AreEqual($"/sk/{GroupId}", await GetRedirectUrl());
    }

    [TestMethod]
    public async Task Index_GroupNotInSkojjt_RedirectsHome()
    {
        SetupUser(groupIds: [GroupId], troopIds: []);
        SetupSemesters();
        _scoutGroupRepository.Setup(r => r.ExistsAsync(GroupId, It.IsAny<CancellationToken>())).ReturnsAsync(false);

        Assert.AreEqual("/", await GetRedirectUrl());
    }

    [TestMethod]
    public async Task Index_LeaderWithOneTroop_RedirectsToTroop()
    {
        SetupUser(groupIds: [GroupId], troopIds: [TroopScoutnetId]);
        SetupSemesters(CurrentSemester);
        SetupTroop(CurrentSemester.Id);

        Assert.AreEqual($"/sk/{GroupId}/t/{CurrentSemester.Id}/{TroopScoutnetId}", await GetRedirectUrl());
    }

    [TestMethod]
    public async Task Index_LeaderWithOneTroopNotInSemester_RedirectsToSemester()
    {
        SetupUser(groupIds: [GroupId], troopIds: [TroopScoutnetId]);
        SetupSemesters(CurrentSemester);

        Assert.AreEqual($"/sk/{GroupId}/t/{CurrentSemester.Id}", await GetRedirectUrl());
    }

    [TestMethod]
    public async Task Index_LeaderWithSeveralTroops_RedirectsToSemester()
    {
        SetupUser(groupIds: [GroupId], troopIds: [TroopScoutnetId, 4712]);
        SetupSemesters(CurrentSemester);
        SetupTroop(CurrentSemester.Id);

        Assert.AreEqual($"/sk/{GroupId}/t/{CurrentSemester.Id}", await GetRedirectUrl());
    }

    [TestMethod]
    public async Task Index_MemberRegistrarWithOneTroop_RedirectsToSemester()
    {
        SetupUser(groupIds: [GroupId], troopIds: [TroopScoutnetId], isMemberRegistrar: true);
        SetupSemesters(CurrentSemester);
        SetupTroop(CurrentSemester.Id);

        Assert.AreEqual($"/sk/{GroupId}/t/{CurrentSemester.Id}", await GetRedirectUrl());
    }
}
