using MedicalCenter.Domain.Patients;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MedicalCenter.Infrastructure.Persistence.Configurations;

internal sealed class PatientConfiguration : IEntityTypeConfiguration<Patient>
{
    public void Configure(EntityTypeBuilder<Patient> builder)
    {
        builder.Property(p => p.FirstName).HasMaxLength(80);
        builder.Property(p => p.LastName).HasMaxLength(80);
        builder.Property(p => p.Email).HasMaxLength(254);
        builder.Property(p => p.Phone).HasMaxLength(32);
        builder.Property(p => p.MedicalId).HasMaxLength(32);
        builder.Ignore(p => p.FullName);
        builder.HasIndex(p => p.MedicalId).IsUnique();
    }
}
