using MedicalCenter.Domain.Doctors;
using MedicalCenter.Domain.Locations;
using MedicalCenter.Domain.Scheduling;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MedicalCenter.Infrastructure.Persistence.Configurations;

internal sealed class DayOffConfiguration : IEntityTypeConfiguration<DayOff>
{
    public void Configure(EntityTypeBuilder<DayOff> builder)
    {
        builder.ToTable("days_off");
        builder.Property(d => d.Reason).HasMaxLength(250);

        builder.HasOne<Location>().WithMany().HasForeignKey(d => d.LocationId).OnDelete(DeleteBehavior.Restrict);
        // Composite FK: a day off can only be recorded at the doctor's own location.
        builder.HasOne<Doctor>().WithMany()
            .HasForeignKey(d => new { d.DoctorId, d.LocationId })
            .HasPrincipalKey(d => new { d.Id, d.LocationId })
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(d => new { d.DoctorId, d.Date }).IsUnique();
        builder.HasIndex(d => new { d.LocationId, d.Date });
    }
}
