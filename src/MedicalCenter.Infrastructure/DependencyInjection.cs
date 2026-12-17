using MedicalCenter.Application.Appointments;
using MedicalCenter.Application.Authentication;
using MedicalCenter.Application.Doctors;
using MedicalCenter.Application.Scheduling;
using MedicalCenter.Infrastructure.Appointments;
using MedicalCenter.Infrastructure.Authentication;
using MedicalCenter.Infrastructure.Doctors;
using MedicalCenter.Infrastructure.Persistence;
using MedicalCenter.Infrastructure.Persistence.Interceptors;
using MedicalCenter.Infrastructure.Scheduling;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace MedicalCenter.Infrastructure;

public static class DependencyInjection
{
    private static readonly LocationScopeConnectionInterceptor ConnectionInterceptor = new();
    private static readonly LocationScopeSaveChangesInterceptor SaveChangesInterceptor = new();
    private static readonly AuditSaveChangesInterceptor AuditInterceptor = new();

    /// <summary>
    /// Registers persistence. <paramref name="connectionStringName"/> selects the database role:
    /// the API uses <c>MedicalCenter</c> (app_user, subject to RLS); the migrator uses <c>MedicalCenterOwner</c>.
    /// </summary>
    public static IServiceCollection AddInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration,
        string connectionStringName = "MedicalCenter")
    {
        var connectionString = configuration.GetConnectionString(connectionStringName)
            ?? throw new InvalidOperationException($"Connection string '{connectionStringName}' is not configured.");

        services.AddDbContext<MedicalCenterDbContext>(options => ConfigureDbContext(options, connectionString));
        services.AddSingleton(TimeProvider.System);

        services.AddScoped<ILoginLookup, LoginLookup>();
        services.AddSingleton<IPasswordVerifier, PasswordVerifier>();

        services.AddScoped<IDoctorRepository, DoctorRepository>();
        services.AddScoped<IScheduleRepository, ScheduleRepository>();
        services.AddScoped<IAppointmentRepository, AppointmentRepository>();

        return services;
    }

    internal static void ConfigureDbContext(DbContextOptionsBuilder options, string connectionString) =>
        options
            .UseNpgsql(connectionString, npgsql => npgsql.MigrationsHistoryTable("__ef_migrations_history"))
            .UseSnakeCaseNamingConvention()
            // Order matters: changes are checked against the caller's scope before they are audited (OI-28).
            .AddInterceptors(ConnectionInterceptor, SaveChangesInterceptor, AuditInterceptor);
}
