using MedicalCenter.Domain.Common;

namespace MedicalCenter.Domain.Scheduling;

/// <summary>A clinic-local date on which a doctor does not see patients (BR-05).</summary>
public sealed class DayOff : Entity, ILocationScoped
{
    private DayOff() { }

    public DayOff(Guid locationId, Guid doctorId, DateOnly date, string? reason, DateTimeOffset createdAtUtc)
    {
        LocationId = locationId;
        DoctorId = doctorId;
        Date = date;
        Reason = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim();
        CreatedAtUtc = createdAtUtc;
    }

    public Guid LocationId { get; private set; }
    public Guid DoctorId { get; private set; }
    public DateOnly Date { get; private set; }
    public string? Reason { get; private set; }
    public DateTimeOffset CreatedAtUtc { get; private set; }
}
