using MedicalCenter.Application.Abstractions;
using MedicalCenter.Domain.Appointments;
using MedicalCenter.Domain.Common;
using MedicalCenter.Domain.Doctors;
using MedicalCenter.Domain.Locations;
using MedicalCenter.Domain.Notifications;
using MedicalCenter.Domain.Patients;
using MedicalCenter.Domain.Scheduling;
using MedicalCenter.Domain.Users;
using MedicalCenter.Infrastructure.Persistence.Auditing;
using MedicalCenter.Infrastructure.Persistence.Interceptors;

using Microsoft.EntityFrameworkCore;

namespace MedicalCenter.Infrastructure.Persistence;

public sealed class MedicalCenterDbContext(
    DbContextOptions<MedicalCenterDbContext> options,
    ICurrentUser currentUser,
    TimeProvider time)
    : DbContext(options)
{
    public const string LocationScopeFilter = "LocationScope";
    public const string OwnDataFilter = "OwnData";

    public DbSet<Location> Locations => Set<Location>();
    public DbSet<Specialty> Specialties => Set<Specialty>();
    public DbSet<Doctor> Doctors => Set<Doctor>();
    public DbSet<Patient> Patients => Set<Patient>();
    public DbSet<Slot> Slots => Set<Slot>();
    public DbSet<DayOff> DaysOff => Set<DayOff>();
    public DbSet<Appointment> Appointments => Set<Appointment>();
    public DbSet<Notification> Notifications => Set<Notification>();
    public DbSet<User> Users => Set<User>();
    public DbSet<UserCredential> UserCredentials => Set<UserCredential>();

    /// <summary>OI-28: append-only; the API's database role may insert but not read, change or delete.</summary>
    public DbSet<AuditEntry> AuditEntries => Set<AuditEntry>();

    /// <summary>The caller; read by the query filters and by the scoping interceptors.</summary>
    public ICurrentUser CurrentUser => currentUser;

    public LocationScope CurrentScope => currentUser.LocationScope;

    /// <summary>The clock the audit interceptor stamps entries with.</summary>
    public TimeProvider Time => time;

    // Query filters must reference members of the context so EF re-evaluates them per context instance.
    private bool IsSystem => currentUser.IsSystem;
    private bool ScopeIsAll => CurrentScope.IsAll;
    private Guid? ScopeLocationId => CurrentScope.LocationId;
    private UserRole? CurrentRole => currentUser.Role;
    private Guid? CurrentUserId => currentUser.UserId;
    private Guid? CurrentPatientId => currentUser.PatientId;

    // OI-28: a failed save must not leave its audit entries tracked for the next save on this context. Handled here
    // because EF Core doesn't call an interceptor's failure hook for concurrency conflicts, the case that matters.
    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        try
        {
            return base.SaveChanges(acceptAllChangesOnSuccess);
        }
        catch
        {
            AuditSaveChangesInterceptor.DiscardPendingEntries(this);
            throw;
        }
    }

    public override async Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        try
        {
            return await base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken).ConfigureAwait(false);
        }
        catch
        {
            AuditSaveChangesInterceptor.DiscardPendingEntries(this);
            throw;
        }
    }

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        // Enums are stored as readable text, except the [Flags] WorkingDays bit mask.
        configurationBuilder.Properties<AppointmentStatus>().HaveConversion<string>().HaveMaxLength(32);
        configurationBuilder.Properties<CancellationSource>().HaveConversion<string>().HaveMaxLength(16);
        configurationBuilder.Properties<NotificationKind>().HaveConversion<string>().HaveMaxLength(64);
        configurationBuilder.Properties<Shift>().HaveConversion<string>().HaveMaxLength(16);
        configurationBuilder.Properties<UserRole>().HaveConversion<string>().HaveMaxLength(16);
        configurationBuilder.Properties<AuditAction>().HaveConversion<string>().HaveMaxLength(16);
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(MedicalCenterDbContext).Assembly);

        // ADR-0002, layer 1: every location-owned entity is filtered by the caller's scope.
        ApplyLocationScope<Doctor>(modelBuilder);
        ApplyLocationScope<Slot>(modelBuilder);
        ApplyLocationScope<DayOff>(modelBuilder);
        ApplyLocationScope<Appointment>(modelBuilder);
        ApplyLocationScope<Notification>(modelBuilder);

        // Accounts: the caller's own account, or the accounts of an administrator's location.
        modelBuilder.Entity<User>().HasQueryFilter(
            OwnDataFilter,
            u => IsSystem
                || u.Id == CurrentUserId
                || (CurrentRole == UserRole.Administrator && u.LocationId == ScopeLocationId));

        // BR-08: a patient sees only their own record; staff see patients (they treat patients of any location).
        modelBuilder.Entity<Patient>().HasQueryFilter(
            OwnDataFilter,
            p => IsSystem
                || CurrentRole == UserRole.Administrator
                || CurrentRole == UserRole.Doctor
                || p.Id == CurrentPatientId);
    }

    private void ApplyLocationScope<TEntity>(ModelBuilder modelBuilder)
        where TEntity : class, ILocationScoped =>
        modelBuilder.Entity<TEntity>().HasQueryFilter(
            LocationScopeFilter,
            e => ScopeIsAll || EF.Property<Guid>(e, nameof(ILocationScoped.LocationId)) == ScopeLocationId);
}
