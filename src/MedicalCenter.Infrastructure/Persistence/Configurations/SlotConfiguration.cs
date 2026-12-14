using MedicalCenter.Domain.Doctors;
using MedicalCenter.Domain.Locations;
using MedicalCenter.Domain.Scheduling;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MedicalCenter.Infrastructure.Persistence.Configurations;

internal sealed class SlotConfiguration : IEntityTypeConfiguration<Slot>
{
    public void Configure(EntityTypeBuilder<Slot> builder)
    {
        builder.HasOne<Location>().WithMany().HasForeignKey(s => s.LocationId).OnDelete(DeleteBehavior.Restrict);
        // Composite FK: a slot's location must be its doctor's location (RLS alone only checks the caller's scope).
        builder.HasOne<Doctor>().WithMany()
            .HasForeignKey(s => new { s.DoctorId, s.LocationId })
            .HasPrincipalKey(d => new { d.Id, d.LocationId })
            .OnDelete(DeleteBehavior.Restrict);

        // Target of the appointment FK, so an appointment's copied location, doctor and start always match its slot.
        builder.HasAlternateKey(s => new { s.Id, s.LocationId, s.DoctorId, s.StartsAtUtc });

        // Idempotent weekly generation (ADR-0007): one slot per doctor per start instant.
        builder.HasIndex(s => new { s.DoctorId, s.StartsAtUtc }).IsUnique();

        // Slot search by location and date range (ADR-0002/0006).
        builder.HasIndex(s => new { s.LocationId, s.StartsAtUtc });

        // Day off and weekly doctor views work on clinic-local dates.
        builder.HasIndex(s => new { s.DoctorId, s.LocalDate });
    }
}
