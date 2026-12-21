using Microsoft.AspNetCore.Mvc;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;
using Skojjt.Core.Authentication;
using Skojjt.Core.Entities;
using Skojjt.Core.Interfaces;
using Skojjt.Shared.DTOs;
using Skojjt.Web.Controllers;

namespace Skojjt.Web.Tests.Controllers;

[TestClass]
public class MeetingsControllerTests
{
    private const int GroupId = 1137;
    private const int TroopId = 42;
    private const int TroopScoutnetId = 4711;
    private const int MeetingId = 7;

    private Mock<IMeetingRepository> _meetingRepository = null!;
    private Mock<ITroopRepository> _troopRepository = null!;
    private Mock<IScoutGroupRepository> _scoutGroupRepository = null!;
    private Mock<ICurrentUserService> _currentUserService = null!;
    private Mock<IUnitOfWork> _unitOfWork = null!;
    private Troop _troop = null!;
    private Meeting _meeting = null!;

    [TestInitialize]
    public void Setup()
    {
        _meetingRepository = new Mock<IMeetingRepository>();
        _troopRepository = new Mock<ITroopRepository>();
        _scoutGroupRepository = new Mock<IScoutGroupRepository>();
        _currentUserService = new Mock<ICurrentUserService>();
        _unitOfWork = new Mock<IUnitOfWork>();

        _troop = new Troop { Id = TroopId, ScoutnetId = TroopScoutnetId, ScoutGroupId = GroupId, Name = "Spårarna" };
        _meeting = new Meeting { Id = MeetingId, TroopId = TroopId, Name = "Möte", Location = "Scouthuset" };

        _troopRepository.Setup(r => r.GetByIdAsync(TroopId, It.IsAny<CancellationToken>())).ReturnsAsync(_troop);
        _meetingRepository.Setup(r => r.GetByIdAsync(MeetingId, It.IsAny<CancellationToken>())).ReturnsAsync(_meeting);
        _meetingRepository.Setup(r => r.AddAsync(It.IsAny<Meeting>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Meeting m, CancellationToken _) => m);
    }

    private MeetingsController CreateController() => new(
        _meetingRepository.Object,
        _troopRepository.Object,
        _scoutGroupRepository.Object,
        _currentUserService.Object,
        _unitOfWork.Object);

    private void SetTroopAccess(bool hasAccess) =>
        _currentUserService.Setup(s => s.HasTroopAccess(GroupId, TroopScoutnetId)).Returns(hasAccess);

    private static MeetingUpsertDto Upsert(string? location) =>
        new(TroopId, new DateOnly(2025, 9, 1), new TimeOnly(18, 30), "Möte", 90, false, location);

    [TestMethod]
    public async Task Update_WithoutTroopAccess_ReturnsForbid()
    {
        SetTroopAccess(false);

        var result = await CreateController().Update(MeetingId, Upsert("Skogen"));

        Assert.IsInstanceOfType<ForbidResult>(result);
        _meetingRepository.Verify(r => r.UpdateAsync(It.IsAny<Meeting>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [TestMethod]
    public async Task Delete_WithoutTroopAccess_ReturnsForbid()
    {
        SetTroopAccess(false);

        var result = await CreateController().Delete(MeetingId);

        Assert.IsInstanceOfType<ForbidResult>(result);
        _meetingRepository.Verify(r => r.DeleteAsync(It.IsAny<Meeting>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [TestMethod]
    public async Task Create_WithoutTroopAccess_ReturnsForbid()
    {
        SetTroopAccess(false);

        var result = await CreateController().Create(Upsert(null));

        Assert.IsInstanceOfType<ForbidResult>(result.Result);
        _meetingRepository.Verify(r => r.AddAsync(It.IsAny<Meeting>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [TestMethod]
    public async Task GetByTroop_WithoutTroopAccess_ReturnsForbid()
    {
        SetTroopAccess(false);

        var result = await CreateController().GetByTroop(TroopId);

        Assert.IsInstanceOfType<ForbidResult>(result.Result);
    }

    [TestMethod]
    public async Task Update_WithNullLocation_KeepsExistingLocation()
    {
        SetTroopAccess(true);

        var result = await CreateController().Update(MeetingId, Upsert(null));

        Assert.IsInstanceOfType<NoContentResult>(result);
        Assert.AreEqual("Scouthuset", _meeting.Location);
        _meetingRepository.Verify(r => r.UpdateAsync(_meeting, It.IsAny<CancellationToken>()), Times.Once);
    }

    [TestMethod]
    public async Task Update_WithLocation_SetsTrimmedLocation()
    {
        SetTroopAccess(true);

        await CreateController().Update(MeetingId, Upsert("  Skogen "));

        Assert.AreEqual("Skogen", _meeting.Location);
    }

    [TestMethod]
    public async Task Create_WithBlankLocation_UsesScoutGroupDefaultWhenTroopHasNone()
    {
        SetTroopAccess(true);
        _scoutGroupRepository.Setup(r => r.GetByIdAsync(GroupId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ScoutGroup { Id = GroupId, DefaultMeetingLocation = "Kårlokalen" });

        var result = await CreateController().Create(Upsert("  "));

        var created = (CreatedAtActionResult)result.Result!;
        Assert.AreEqual("Kårlokalen", ((MeetingDetailDto)created.Value!).Location);
    }

    [TestMethod]
    public async Task Create_TruncatesLongDefaultLocation()
    {
        SetTroopAccess(true);
        _troop.DefaultMeetingLocation = new string('x', 80);

        var result = await CreateController().Create(Upsert(null));

        var created = (CreatedAtActionResult)result.Result!;
        Assert.AreEqual(Meeting.MaxLocationLength, ((MeetingDetailDto)created.Value!).Location.Length);
    }

    [TestMethod]
    public async Task Create_WithTooLongLocation_ReturnsBadRequest()
    {
        SetTroopAccess(true);

        var result = await CreateController().Create(Upsert(new string('x', Meeting.MaxLocationLength + 1)));

        Assert.IsInstanceOfType<BadRequestObjectResult>(result.Result);
    }
}
