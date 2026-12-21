using Microsoft.AspNetCore.Mvc;
using Skojjt.Core.Authentication;
using Skojjt.Core.Entities;
using Skojjt.Core.Interfaces;

namespace Skojjt.Web.Controllers;

/// <summary>
/// Post-login landing. Sends users with a single scope straight to where they work:
/// a leader with one troop to that troop, a user with one scout group to the group's semester page.
/// Everyone else (several groups, admins in admin mode) gets the home page.
/// </summary>
[Route("start")]
public class StartController : Controller
{
    private readonly ICurrentUserService _currentUserService;
    private readonly IAdminModeService _adminModeService;
    private readonly IScoutGroupRepository _scoutGroupRepository;
    private readonly ISemesterRepository _semesterRepository;
    private readonly ITroopRepository _troopRepository;

    public StartController(
        ICurrentUserService currentUserService,
        IAdminModeService adminModeService,
        IScoutGroupRepository scoutGroupRepository,
        ISemesterRepository semesterRepository,
        ITroopRepository troopRepository)
    {
        _currentUserService = currentUserService;
        _adminModeService = adminModeService;
        _scoutGroupRepository = scoutGroupRepository;
        _semesterRepository = semesterRepository;
        _troopRepository = troopRepository;
    }

    [HttpGet("")]
    public async Task<IActionResult> Index(CancellationToken ct)
    {
        return LocalRedirect(await GetLandingUrlAsync(ct));
    }

    private async Task<string> GetLandingUrlAsync(CancellationToken ct)
    {
        var user = _currentUserService.GetCurrentUser();
        if (user == null)
            return "/";

        // Admins in admin mode can reach every group, so there is no single obvious destination
        if (user.IsAdmin && _adminModeService.IsAdminModeActive)
            return "/";

        var groupIds = _currentUserService.GetAccessibleGroupIds();
        if (groupIds.Count != 1)
            return "/";

        var scoutGroupId = groupIds[0];

        // Prefer the current semester, but fall back to the latest one with troops
        // (e.g. early in a semester before the Scoutnet import has been run)
        var currentSemesterId = Semester.GetCurrentSemester().Id;
        var semesters = await _semesterRepository.GetByScoutGroupAsync(scoutGroupId, ct);
        var semester = semesters.FirstOrDefault(s => s.Id <= currentSemesterId);
        if (semester == null)
        {
            // The group may not have been imported into Skojjt yet
            return await _scoutGroupRepository.ExistsAsync(scoutGroupId, ct)
                ? $"/sk/{scoutGroupId}"
                : "/";
        }

        // Member registrars have access to all troops, so only plain leaders go straight to their troop
        var troopIds = _currentUserService.GetAccessibleTroopIds();
        if (!_currentUserService.IsMemberRegistrar(scoutGroupId) && troopIds.Count == 1)
        {
            var troopScoutnetId = troopIds.First();
            var troop = await _troopRepository.GetByScoutnetIdAndSemesterAsync(scoutGroupId, troopScoutnetId, semester.Id, ct);
            if (troop != null)
                return $"/sk/{scoutGroupId}/t/{semester.Id}/{troopScoutnetId}";
        }

        return $"/sk/{scoutGroupId}/t/{semester.Id}";
    }
}
