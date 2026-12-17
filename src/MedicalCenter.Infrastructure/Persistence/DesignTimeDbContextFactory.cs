using MedicalCenter.Application.Abstractions;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace MedicalCenter.Infrastructure.Persistence;

/// <summary>Used only by <c>dotnet ef migrations add</c>; it never opens a connection.</summary>
internal sealed class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<MedicalCenterDbContext>
{
    public MedicalCenterDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<MedicalCenterDbContext>();
        DependencyInjection.ConfigureDbContext(options, "Host=localhost;Database=medical_center;Username=app_owner");
        return new MedicalCenterDbContext(options.Options, new SystemCurrentUser(), TimeProvider.System);
    }
}
