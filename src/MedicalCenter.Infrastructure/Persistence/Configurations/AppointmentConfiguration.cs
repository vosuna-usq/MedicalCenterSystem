using MedicalCenter.Domain.Appointments;
using MedicalCenter.Domain.Locations;
using MedicalCenter.Domain.Patients;
using MedicalCenter.Domain.Scheduling;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MedicalCenter.Infrastructure.Persistence.Configurations;

internal sealed class AppointmentConfiguration : IEntityTypeConfiguration<Appointment>
{
    public const string ActiveSlotIndexName = "ux_appointments_active_slot";

    /// <summary>
    /// <c>status IN ('Confirmed', 'PendingEligibility')</c>, built from the domain so the database invariant and
    /// <see cref="AppointmentStatuses.HoldingSlot"/> can never drift apart (ADR-0003).
    /// </summary>
    public static readonly string HoldingSlotPredicate =
        $"status IN ({string.Join(", ", AppointmentStatuses.HoldingSlot.Select(s => $"'{s}'").Order(StringComparer.Ordinal))})";

    public void Configure(EntityTypeBuilder<Appointment> builder)
    {
        builder.Property(a => a.StatusReason).HasMaxLength(500);
        builder.Property(a => a.Version).IsRowVersion(); // maps to Postgres xmin

        builder.HasOne<Location>().WithMany().HasForeignKey(a => a.LocationId).OnDelete(DeleteBehavior.Restrict);
        // Composite FK to the slot: the copied location, doctor and start can never disagree with the slot
        // (and, through the slot's own composite FK, with the doctor's location).
        builder.HasOne<Slot>().WithMany()
            .HasForeignKey(a => new { a.SlotId, a.LocationId, a.DoctorId, a.StartsAtUtc })
            .HasPrincipalKey(s => new { s.Id, s.LocationId, s.DoctorId, s.StartsAtUtc })
            .HasConstraintName("fk_appointments_slot_consistency")
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Patient>().WithMany().HasForeignKey(a => a.PatientId).OnDelete(DeleteBehavior.Restrict);

        // BR-03 / ADR-0003: at most one slot-holding appointment per slot, enforced by the database.
        builder.HasIndex(a => a.SlotId, ActiveSlotIndexName)
            .IsUnique()
            .HasFilter(HoldingSlotPredicate)
            .HasDatabaseName(ActiveSlotIndexName);

        // A slot's full appointment history (cancelled, expired, ...) is served by the index EF creates for the
        // composite FK above, which leads with slot_id.

        builder.HasIndex(a => new { a.PatientId, a.StartsAtUtc });
        builder.HasIndex(a => new { a.DoctorId, a.StartsAtUtc });
        builder.HasIndex(a => new { a.LocationId, a.StartsAtUtc });

        // The eligibility worker scans pending holds by expiry (ADR-0004).
        builder.HasIndex(a => a.HoldExpiresAtUtc, "ix_appointments_pending_hold_expiry")
            .HasFilter($"status = '{AppointmentStatus.PendingEligibility}'")
            .HasDatabaseName("ix_appointments_pending_hold_expiry");
    }
}
