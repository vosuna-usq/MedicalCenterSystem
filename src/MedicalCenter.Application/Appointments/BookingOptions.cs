using System.ComponentModel.DataAnnotations;

namespace MedicalCenter.Application.Appointments;

/// <summary>Booking settings (section <c>Booking</c>), validated at start-up (OI-03).</summary>
public sealed class BookingOptions
{
    public const string SectionName = "Booking";

    /// <summary>How long a <c>PendingEligibility</c> booking holds its slot (ADR-0004); never past the slot start.</summary>
    [Range(typeof(TimeSpan), "00:01:00", "02:00:00")]
    public TimeSpan HoldDuration { get; set; } = TimeSpan.FromMinutes(15);
}
