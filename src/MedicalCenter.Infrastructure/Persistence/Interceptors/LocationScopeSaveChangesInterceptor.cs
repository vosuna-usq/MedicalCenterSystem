using MedicalCenter.Application.Abstractions;
using MedicalCenter.Domain.Common;
using MedicalCenter.Domain.Patients;
using MedicalCenter.Domain.Users;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace MedicalCenter.Infrastructure.Persistence.Interceptors;

/// <summary>
/// ADR-0002, layer 1 (writes): refuses changes outside the caller's reach before the database's RLS would:
/// location-owned rows outside the caller's location, accounts and credentials unless the caller is the system,
/// and patient records unless the caller is an administrator or the patient themself.
/// </summary>
internal sealed class LocationScopeSaveChangesInterceptor : SaveChangesInterceptor
{
    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        Validate(eventData.Context);
        return result;
    }

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData,
        InterceptionResult<int> result,
        CancellationToken cancellationToken = default)
    {
        Validate(eventData.Context);
        return ValueTask.FromResult(result);
    }

    private static void Validate(DbContext? context)
    {
        if (context is not MedicalCenterDbContext db || db.CurrentUser.IsSystem)
        {
            return;
        }

        var user = db.CurrentUser;
        foreach (var entry in db.ChangeTracker.Entries())
        {
            if (entry.State is not (EntityState.Added or EntityState.Modified or EntityState.Deleted))
            {
                continue;
            }

            switch (entry.Entity)
            {
                case User or UserCredential:
                    // No request path manages accounts yet; they are created by the migrator (system).
                    throw new LocationScopeViolationException(entry.Entity.GetType(), user.LocationId ?? Guid.Empty);

                case Patient patient when user.Role != UserRole.Administrator && patient.Id != user.PatientId:
                    throw new LocationScopeViolationException(typeof(Patient), Guid.Empty);

                case ILocationScoped:
                    EnsureLocationAllowed(entry, user.LocationScope);
                    break;
            }
        }
    }

    private static void EnsureLocationAllowed(EntityEntry entry, LocationScope scope)
    {
        var property = entry.Property(nameof(ILocationScoped.LocationId));
        var current = (Guid)property.CurrentValue!;
        var original = entry.State == EntityState.Added ? current : (Guid)property.OriginalValue!;

        if (!scope.Allows(current) || !scope.Allows(original))
        {
            throw new LocationScopeViolationException(entry.Entity.GetType(), current);
        }
    }
}
