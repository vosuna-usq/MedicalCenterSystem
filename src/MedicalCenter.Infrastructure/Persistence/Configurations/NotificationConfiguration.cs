using MedicalCenter.Domain.Appointments;
using MedicalCenter.Domain.Locations;
using MedicalCenter.Domain.Notifications;
using MedicalCenter.Domain.Patients;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MedicalCenter.Infrastructure.Persistence.Configurations;

internal sealed class NotificationConfiguration : IEntityTypeConfiguration<Notification>
{
    public void Configure(EntityTypeBuilder<Notification> builder)
    {
        builder.Property(n => n.Message).HasMaxLength(500);

        builder.HasOne<Location>().WithMany().HasForeignKey(n => n.LocationId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Patient>().WithMany().HasForeignKey(n => n.PatientId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Appointment>().WithMany().HasForeignKey(n => n.AppointmentId).OnDelete(DeleteBehavior.Restrict);

        // A future sender picks up unsent messages in order.
        builder.HasIndex(n => n.CreatedAtUtc, "ix_notifications_unsent")
            .HasFilter("sent_at_utc IS NULL")
            .HasDatabaseName("ix_notifications_unsent");
    }
}
