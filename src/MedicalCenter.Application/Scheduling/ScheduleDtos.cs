namespace MedicalCenter.Application.Scheduling;

public sealed record GenerateWeekResult(
    Guid LocationId,
    string TimeZone,
    DateOnly WeekStart,
    DateOnly WeekEnd,
    int Doctors,
    int SlotsPlanned,
    int SlotsCreated);

/// <summary>
/// One slot as the clinic sees it (ADR-0007): the UTC instant, plus the same instant with the location's offset
/// so a client shows clinic-local time without its own time zone rules.
/// </summary>
public sealed record SlotDto(Guid Id, DateTimeOffset StartsAtUtc, DateTimeOffset LocalStart, DateTimeOffset LocalEnd, bool IsBookable);

public sealed record ScheduleDayDto(DateOnly Date, DayOfWeek DayOfWeek, bool IsDayOff, IReadOnlyList<SlotDto> Slots);

public sealed record WeekScheduleDto(Guid DoctorId, string TimeZone, DateOnly WeekStart, DateOnly WeekEnd, IReadOnlyList<ScheduleDayDto> Days);

public sealed record DayOffInput(DateOnly Date, string? Reason);

public sealed record DayOffDto(Guid Id, Guid DoctorId, DateOnly Date, string? Reason, DateTimeOffset CreatedAtUtc);

public sealed record DayOffResult(DayOffDto DayOff, int SlotsBlocked, IReadOnlyList<Guid> CancelledAppointmentIds);
