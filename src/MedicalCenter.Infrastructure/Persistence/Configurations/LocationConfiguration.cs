using MedicalCenter.Domain.Locations;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MedicalCenter.Infrastructure.Persistence.Configurations;

internal sealed class LocationConfiguration : IEntityTypeConfiguration<Location>
{
    public void Configure(EntityTypeBuilder<Location> builder)
    {
        builder.Property(l => l.Code).HasMaxLength(16);
        builder.Property(l => l.Name).HasMaxLength(120);
        builder.Property(l => l.Address).HasMaxLength(250);
        builder.Property(l => l.TimeZone).HasMaxLength(64);
        builder.Ignore(l => l.TimeZoneInfo);
        builder.HasIndex(l => l.Code).IsUnique();
    }
}
