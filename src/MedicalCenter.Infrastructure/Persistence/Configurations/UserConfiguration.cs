using MedicalCenter.Domain.Doctors;
using MedicalCenter.Domain.Locations;
using MedicalCenter.Domain.Patients;
using MedicalCenter.Domain.Users;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MedicalCenter.Infrastructure.Persistence.Configurations;

internal sealed class UserConfiguration : IEntityTypeConfiguration<User>
{
    public void Configure(EntityTypeBuilder<User> builder)
    {
        builder.Property(u => u.Email).HasMaxLength(254);
        builder.HasIndex(u => u.Email).IsUnique();
        builder.HasIndex(u => u.DoctorId).IsUnique();
        builder.HasIndex(u => u.PatientId).IsUnique();

        builder.HasOne<Location>().WithMany().HasForeignKey(u => u.LocationId).OnDelete(DeleteBehavior.Restrict);
        // Composite FK: a doctor's account carries the doctor's own location (MATCH SIMPLE: skipped for other roles).
        builder.HasOne<Doctor>().WithMany()
            .HasForeignKey(u => new { u.DoctorId, u.LocationId })
            .HasPrincipalKey(d => new { d.Id, d.LocationId })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Patient>().WithMany().HasForeignKey(u => u.PatientId).OnDelete(DeleteBehavior.Restrict);

        // The account shape per role is enforced by the database, not only by the factory methods.
        builder.ToTable(t => t.HasCheckConstraint(
            "ck_users_role_shape",
            $"""
            (role = '{UserRole.Patient}' AND patient_id IS NOT NULL AND location_id IS NULL AND doctor_id IS NULL)
            OR (role = '{UserRole.Doctor}' AND doctor_id IS NOT NULL AND location_id IS NOT NULL AND patient_id IS NULL)
            OR (role = '{UserRole.Administrator}' AND location_id IS NOT NULL AND doctor_id IS NULL AND patient_id IS NULL)
            """));
    }
}
