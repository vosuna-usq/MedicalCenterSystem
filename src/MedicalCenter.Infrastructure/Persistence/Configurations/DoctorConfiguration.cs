using MedicalCenter.Domain.Doctors;
using MedicalCenter.Domain.Locations;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MedicalCenter.Infrastructure.Persistence.Configurations;

internal sealed class DoctorConfiguration : IEntityTypeConfiguration<Doctor>
{
    public void Configure(EntityTypeBuilder<Doctor> builder)
    {
        builder.Property(d => d.FirstName).HasMaxLength(80);
        builder.Property(d => d.LastName).HasMaxLength(80);
        builder.Ignore(d => d.FullName);

        builder.HasOne<Location>().WithMany().HasForeignKey(d => d.LocationId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Specialty>().WithMany().HasForeignKey(d => d.SpecialtyId).OnDelete(DeleteBehavior.Restrict);

        // Target of the composite foreign keys that pin slots, days off and accounts to the doctor's own location.
        builder.HasAlternateKey(d => new { d.Id, d.LocationId });

        // Slot search filters doctors by location and specialty.
        builder.HasIndex(d => new { d.LocationId, d.SpecialtyId });
    }
}
