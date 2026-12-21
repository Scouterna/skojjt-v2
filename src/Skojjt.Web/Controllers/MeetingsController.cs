using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Skojjt.Core.Authentication;
using Skojjt.Core.Entities;
using Skojjt.Core.Interfaces;
using Skojjt.Shared.DTOs;

namespace Skojjt.Web.Controllers;

[ApiController]
[Route("api/v1/[controller]")]
[Authorize]
public class MeetingsController : ControllerBase
{
    private readonly IMeetingRepository _meetingRepository;
    private readonly ITroopRepository _troopRepository;
    private readonly IScoutGroupRepository _scoutGroupRepository;
    private readonly ICurrentUserService _currentUserService;
    private readonly IUnitOfWork _unitOfWork;

    public MeetingsController(
        IMeetingRepository meetingRepository,
        ITroopRepository troopRepository,
        IScoutGroupRepository scoutGroupRepository,
        ICurrentUserService currentUserService,
        IUnitOfWork unitOfWork)
    {
        _meetingRepository = meetingRepository;
        _troopRepository = troopRepository;
        _scoutGroupRepository = scoutGroupRepository;
        _currentUserService = currentUserService;
        _unitOfWork = unitOfWork;
    }

    [HttpGet]
    public async Task<ActionResult<IEnumerable<MeetingSummaryDto>>> GetByTroop([FromQuery] int troopId)
    {
        var troop = await _troopRepository.GetByIdAsync(troopId);
        if (troop == null)
            return NotFound();
        if (!HasTroopAccess(troop))
            return Forbid();

        var meetings = await _meetingRepository.GetByTroopAsync(troopId);
        return Ok(meetings.Select(m => new MeetingSummaryDto(
            m.Id,
            m.TroopId,
            m.MeetingDate,
            m.StartTime,
            m.Name,
            m.DurationMinutes,
            m.IsHike,
            m.Attendances.Count,
            m.Location
        )));
    }

    [HttpGet("{id}")]
    public async Task<ActionResult<MeetingDetailDto>> GetById(int id)
    {
        var meeting = await _meetingRepository.GetWithAttendanceAsync(id);
        if (meeting == null)
            return NotFound();

        var troop = await _troopRepository.GetByIdAsync(meeting.TroopId);
        if (troop == null || !HasTroopAccess(troop))
            return Forbid();

        return Ok(new MeetingDetailDto(
            meeting.Id,
            meeting.TroopId,
            troop.Name,
            meeting.MeetingDate,
            meeting.StartTime,
            meeting.Name,
            meeting.DurationMinutes,
            meeting.IsHike,
            meeting.Attendances.Select(a => a.PersonId).ToList(),
            meeting.Location
        ));
    }

    [HttpPost]
    public async Task<ActionResult<MeetingDetailDto>> Create([FromBody] MeetingUpsertDto request)
    {
        if (request.Location?.Trim().Length > Meeting.MaxLocationLength)
            return BadRequest($"Location must be at most {Meeting.MaxLocationLength} characters.");

        var troop = await _troopRepository.GetByIdAsync(request.TroopId);
        if (troop == null)
            return BadRequest($"Troop {request.TroopId} not found.");
        if (!HasTroopAccess(troop))
            return Forbid();

        var meeting = new Meeting
        {
            TroopId = request.TroopId,
            MeetingDate = request.MeetingDate,
            StartTime = request.StartTime,
            Name = request.Name,
            DurationMinutes = request.DurationMinutes,
            IsHike = request.IsHike,
            Location = string.IsNullOrWhiteSpace(request.Location)
                ? await GetDefaultMeetingLocationAsync(troop)
                : request.Location.Trim()
        };

        await _meetingRepository.AddAsync(meeting);
        await _unitOfWork.SaveChangesAsync();

        return CreatedAtAction(nameof(GetById), new { id = meeting.Id },
            new MeetingDetailDto(meeting.Id, meeting.TroopId, troop.Name, meeting.MeetingDate,
                meeting.StartTime, meeting.Name, meeting.DurationMinutes, meeting.IsHike, new List<int>(), meeting.Location));
    }

    [HttpPut("{id}")]
    public async Task<ActionResult> Update(int id, [FromBody] MeetingUpsertDto request)
    {
        if (request.Location?.Trim().Length > Meeting.MaxLocationLength)
            return BadRequest($"Location must be at most {Meeting.MaxLocationLength} characters.");

        var meeting = await _meetingRepository.GetByIdAsync(id);
        if (meeting == null)
            return NotFound();
        if (!await HasMeetingAccessAsync(meeting))
            return Forbid();

        meeting.Name = request.Name;
        meeting.StartTime = request.StartTime;
        meeting.DurationMinutes = request.DurationMinutes;
        meeting.IsHike = request.IsHike;
        if (request.Location != null)
            meeting.Location = request.Location.Trim();

        await _meetingRepository.UpdateAsync(meeting);
        await _unitOfWork.SaveChangesAsync();

        return NoContent();
    }

    [HttpDelete("{id}")]
    public async Task<ActionResult> Delete(int id)
    {
        var meeting = await _meetingRepository.GetByIdAsync(id);
        if (meeting == null)
            return NotFound();
        if (!await HasMeetingAccessAsync(meeting))
            return Forbid();

        await _meetingRepository.DeleteAsync(meeting);
        await _unitOfWork.SaveChangesAsync();

        return NoContent();
    }

    [HttpPut("{id}/attendance")]
    public async Task<ActionResult> UpdateAttendance(int id, [FromBody] AttendanceUpdateDto request)
    {
        var meeting = await _meetingRepository.GetWithAttendanceAsync(id);
        if (meeting == null)
            return NotFound();
        if (!await HasMeetingAccessAsync(meeting))
            return Forbid();

        // Clear existing attendance
        meeting.Attendances.Clear();

        // Add new attendance records
        foreach (var personId in request.AttendingPersonIds)
        {
            meeting.Attendances.Add(new MeetingAttendance
            {
                MeetingId = id,
                PersonId = personId
            });
        }

        await _unitOfWork.SaveChangesAsync();
        return NoContent();
    }

    [HttpPost("{id}/attendance/toggle")]
    public async Task<ActionResult> ToggleAttendance(int id, [FromBody] AttendanceToggleDto request)
    {
        var meeting = await _meetingRepository.GetWithAttendanceAsync(id);
        if (meeting == null)
            return NotFound();
        if (!await HasMeetingAccessAsync(meeting))
            return Forbid();

        var existing = meeting.Attendances.FirstOrDefault(a => a.PersonId == request.PersonId);

        if (request.IsAttending && existing == null)
        {
            meeting.Attendances.Add(new MeetingAttendance
            {
                MeetingId = id,
                PersonId = request.PersonId
            });
        }
        else if (!request.IsAttending && existing != null)
        {
            meeting.Attendances.Remove(existing);
        }

        await _unitOfWork.SaveChangesAsync();
        return Ok(new { attending = request.IsAttending });
    }

    private bool HasTroopAccess(Troop troop) =>
        _currentUserService.HasTroopAccess(troop.ScoutGroupId, troop.ScoutnetId);

    private async Task<bool> HasMeetingAccessAsync(Meeting meeting)
    {
        var troop = await _troopRepository.GetByIdAsync(meeting.TroopId);
        return troop != null && HasTroopAccess(troop);
    }

    /// <summary>
    /// Troop default meeting location, falling back to the scout group's, or empty if neither is set.
    /// </summary>
    private async Task<string> GetDefaultMeetingLocationAsync(Troop troop)
    {
        var location = troop.DefaultMeetingLocation;
        if (string.IsNullOrWhiteSpace(location))
        {
            var scoutGroup = await _scoutGroupRepository.GetByIdAsync(troop.ScoutGroupId);
            location = scoutGroup?.DefaultMeetingLocation;
        }

        // Default columns allow longer values than Meeting.Location
        location = location?.Trim() ?? string.Empty;
        return location.Length > Meeting.MaxLocationLength ? location[..Meeting.MaxLocationLength] : location;
    }
}
