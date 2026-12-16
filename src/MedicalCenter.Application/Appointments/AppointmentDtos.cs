using MedicalCenter.Application.Scheduling;
using MedicalCenter.Domain.Appointments;

namespace MedicalCenter.Application.Appointments;

/// <summary>
/// Slot search filters; every one is optional and they combine. Dates are clinic-local (ADR-0007) and default to
/// the next 7 days.
/// </summary>
public sealed record SlotSearchCriteria(
    Guid? LocationId,
    Guid? SpecialtyId,
    Guid? DoctorId,
    DateOnly? From,
    DateOnly? To,
    int Page = 1,
    int PageSize = 20);

/// <summary>
/// A free slot as a patient sees it: the UTC instant, the same instant with the clinic's offset, and the clinic's
/// IANA time zone, so a client never has to guess which time is meant (ADR-0007).
/// </summary>
public sealed record AvailableSlotDto(
    Guid SlotId,
    Guid LocationId,
    string LocationName,
    string TimeZone,
    Guid DoctorId,
    string DoctorName,
    Guid SpecialtyId,
    string SpecialtyName,
    DateTimeOffset StartsAtUtc,
    DateTimeOffset LocalStart,
    DateTimeOffset LocalEnd);

/// <summary>A page of results. <see cref="HasMore"/> avoids a COUNT(*) on every search.</summary>
public sealed record PagedResult<T>(IReadOnlyList<T> Items, int Page, int PageSize, bool HasMore);

public sealed record AppointmentDto(
    Guid Id,
    AppointmentStatus Status,
    Guid SlotId,
    Guid LocationId,
    string LocationName,
    string TimeZone,
    Guid DoctorId,
    string DoctorName,
    string SpecialtyName,
    Guid PatientId,
    string PatientName,
    DateTimeOffset StartsAtUtc,
    DateTimeOffset LocalStart,
    DateTimeOffset LocalEnd,
    DateTimeOffset? HoldExpiresAtUtc,
    CancellationSource? CancelledBy,
    string? StatusReason);

/// <summary>An administrator's filters for the location's appointments. Dates are clinic-local.</summary>
public sealed record LocationAppointmentsCriteria(
    DateOnly? From,
    DateOnly? To,
    Guid? DoctorId,
    AppointmentStatus? Status,
    int Page = 1,
    int PageSize = 50);

/// <summary>
/// BR-08: what a doctor sees of a patient on their own schedule: the name and the booking status, nothing else
/// (no contact details or medical ID).
/// </summary>
public sealed record DoctorAppointmentDto(Guid Id, AppointmentStatus Status, string PatientName);

public sealed record DoctorSlotDto(SlotDto Slot, DoctorAppointmentDto? Appointment);

public sealed record DoctorDayDto(DateOnly Date, DayOfWeek DayOfWeek, bool IsDayOff, IReadOnlyList<DoctorSlotDto> Slots);

public sealed record DoctorWeekDto(Guid DoctorId, string TimeZone, DateOnly WeekStart, DateOnly WeekEnd, IReadOnlyList<DoctorDayDto> Days);
