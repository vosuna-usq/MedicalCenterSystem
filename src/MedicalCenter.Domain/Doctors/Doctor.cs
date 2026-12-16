using MedicalCenter.Domain.Common;
using MedicalCenter.Domain.Scheduling;

namespace MedicalCenter.Domain.Doctors;

/// <summary>A specialist working at exactly one location, in one shift, on a set of weekdays.</summary>
public sealed class Doctor : Entity, ILocationScoped
{
    private Doctor() { }

    public Doctor(
        Guid locationId,
        Guid specialtyId,
        string firstName,
        string lastName,
        Shift shift,
        WorkingDays workingDays,
        bool coversSundayEmergencies,
        Guid? id = null)
    {
        Id = id ?? Guid.CreateVersion7();
        LocationId = locationId;
        UpdateDetails(firstName, lastName, specialtyId, coversSundayEmergencies);
        ChangeSchedule(shift, workingDays);
        IsActive = true;
    }

    public Guid LocationId { get; private set; }
    public Guid SpecialtyId { get; private set; }
    public string FirstName { get; private set; } = null!;
    public string LastName { get; private set; } = null!;
    public Shift Shift { get; private set; }
    public WorkingDays WorkingDays { get; private set; }

    /// <summary>Informational only: Sunday emergencies are not booked through the system.</summary>
    public bool CoversSundayEmergencies { get; private set; }

    public bool IsActive { get; private set; }

    public string FullName => $"{FirstName} {LastName}";

    /// <summary>Name, specialty and the Sunday flag. The location never changes: a move is a new doctor record.</summary>
    public void UpdateDetails(string firstName, string lastName, Guid specialtyId, bool coversSundayEmergencies)
    {
        if (string.IsNullOrWhiteSpace(firstName) || string.IsNullOrWhiteSpace(lastName))
        {
            throw new DomainException("doctor.name_required", "A doctor needs a first and a last name.");
        }

        FirstName = firstName.Trim();
        LastName = lastName.Trim();
        SpecialtyId = specialtyId;
        CoversSundayEmergencies = coversSundayEmergencies;
    }

    /// <summary>
    /// Shift and working days (BR-01). Slots already generated are not touched: the caller refuses the change while
    /// the doctor has future slots, so no slot is left outside the new schedule.
    /// </summary>
    public void ChangeSchedule(Shift shift, WorkingDays workingDays)
    {
        if (!Enum.IsDefined(shift))
        {
            throw new DomainException("doctor.invalid_shift", "The shift must be Morning or Afternoon.");
        }

        if (workingDays == WorkingDays.None)
        {
            throw new DomainException("doctor.no_working_days", "A doctor must work at least one day.");
        }

        if (!workingDays.IsValid())
        {
            throw new DomainException("doctor.invalid_working_day", "Working days run Monday to Saturday.");
        }

        Shift = shift;
        WorkingDays = workingDays;
    }

    /// <summary>BR-01: slots exist only inside the doctor's shift and working days.</summary>
    public bool WorksAt(DateOnly localDate, TimeOnly localStart)
    {
        if (!WorkingDays.Includes(localDate.DayOfWeek))
        {
            return false;
        }

        // Compare start times only: TimeOnly arithmetic wraps at midnight, so "start + 1h <= end" would accept 23:00.
        var (start, end) = ShiftHours.For(Shift);
        var lastStart = end.Add(-Slot.Duration);
        return localStart >= start && localStart <= lastStart;
    }
}
