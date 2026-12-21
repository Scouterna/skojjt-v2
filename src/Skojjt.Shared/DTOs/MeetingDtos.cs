namespace Skojjt.Shared.DTOs;

/// <summary>
/// DTO for meeting summary in lists.
/// </summary>
public record MeetingSummaryDto(
    int Id,
    int TroopId,
    DateOnly MeetingDate,
    TimeOnly StartTime,
    string Name,
    int DurationMinutes,
    bool IsHike,
    int AttendanceCount,
    string Location = ""
);

/// <summary>
/// DTO for meeting detailed information with attendance.
/// </summary>
public record MeetingDetailDto(
    int Id,
    int TroopId,
    string? TroopName,
    DateOnly MeetingDate,
    TimeOnly StartTime,
    string Name,
    int DurationMinutes,
    bool IsHike,
    List<int> AttendingPersonIds,
    string Location = ""
);

/// <summary>
/// DTO for creating/updating a meeting.
/// On create, a null or blank <paramref name="Location"/> uses the troop's or scout group's
/// default meeting location. On update, null keeps the existing value and empty clears it.
/// </summary>
public record MeetingUpsertDto(
    int TroopId,
    DateOnly MeetingDate,
    TimeOnly StartTime,
    string Name,
    int DurationMinutes,
    bool IsHike,
    string? Location = null
);

/// <summary>
/// DTO for updating meeting attendance.
/// </summary>
public record AttendanceUpdateDto(
    int MeetingId,
    List<int> AttendingPersonIds
);

/// <summary>
/// DTO for single attendance toggle.
/// </summary>
public record AttendanceToggleDto(
    int MeetingId,
    int PersonId,
    bool IsAttending
);
