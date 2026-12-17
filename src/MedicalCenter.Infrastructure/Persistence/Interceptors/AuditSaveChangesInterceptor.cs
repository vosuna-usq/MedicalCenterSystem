using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Serialization;

using MedicalCenter.Domain.Appointments;
using MedicalCenter.Domain.Common;
using MedicalCenter.Domain.Doctors;
using MedicalCenter.Domain.Scheduling;
using MedicalCenter.Infrastructure.Persistence.Auditing;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace MedicalCenter.Infrastructure.Persistence.Interceptors;

/// <summary>
/// OI-28: adds an <see cref="AuditEntry"/> for every tracked change to a doctor, a day off or an appointment, so it
/// is saved by the same <c>SaveChanges</c>, in the same transaction: a change and its audit row commit or roll back
/// together. Registered after <see cref="LocationScopeSaveChangesInterceptor"/>, so only changes that passed the
/// scoping checks are recorded.
/// </summary>
/// <remarks>
/// Writes done with raw SQL are not tracked and so not audited here: slot generation and the slots a day off makes
/// unbookable. Both follow from an audited change or are idempotent bulk work; the day off itself, and every
/// appointment it cancels, are audited.
/// </remarks>
internal sealed class AuditSaveChangesInterceptor : SaveChangesInterceptor
{
    private static readonly HashSet<Type> AuditedTypes = [typeof(Doctor), typeof(DayOff), typeof(Appointment)];

    /// <summary>
    /// Bookkeeping that isn't a business change: the eligibility worker stamps these on every pass as its lease
    /// (ADR-0004). A change to these alone writes no audit row.
    /// </summary>
    private static readonly HashSet<string> IgnoredProperties =
    [
        nameof(Appointment.LastEligibilityAttemptAtUtc),
        nameof(Appointment.EligibilityAttempts),
    ];

    private static readonly JsonSerializerOptions Json = new()
    {
        Converters = { new JsonStringEnumConverter() },
    };

    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        AddAuditEntries(eventData.Context);
        return result;
    }

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData,
        InterceptionResult<int> result,
        CancellationToken cancellationToken = default)
    {
        AddAuditEntries(eventData.Context);
        return ValueTask.FromResult(result);
    }

    /// <summary>
    /// After a failed save (an xmin conflict the worker or a booking recovers from), forgets the audit entries that
    /// save added: the next <c>SaveChanges</c> on the same context would otherwise record a change that never happened.
    /// A retry describes its own changes again. Called by <see cref="MedicalCenterDbContext"/> when a save throws: EF Core
    /// doesn't call an interceptor's failure hook for concurrency conflicts.
    /// </summary>
    internal static void DiscardPendingEntries(DbContext context)
    {
        foreach (var entry in context.ChangeTracker.Entries<AuditEntry>().Where(e => e.State == EntityState.Added).ToList())
        {
            entry.State = EntityState.Detached;
        }
    }

    private static void AddAuditEntries(DbContext? context)
    {
        if (context is not MedicalCenterDbContext db)
        {
            return;
        }

        // Materialised first: adding audit entries changes the tracker while we'd still be enumerating it.
        var changed = db.ChangeTracker.Entries()
            .Where(e => e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted
                && AuditedTypes.Contains(e.Metadata.ClrType))
            .ToList();
        if (changed.Count == 0)
        {
            return;
        }

        var user = db.CurrentUser;
        var actorRole = user.IsSystem ? "System" : user.Role?.ToString() ?? "Unknown";
        var actorUserId = user.IsSystem ? null : user.UserId;
        var nowUtc = db.Time.GetUtcNow();
        var traceId = Activity.Current?.TraceId.ToHexString();

        foreach (var entry in changed)
        {
            var (action, changes) = Describe(entry);
            if (changes.Count == 0)
            {
                continue;
            }

            db.AuditEntries.Add(new AuditEntry(
                nowUtc,
                (Guid)entry.Property(nameof(ILocationScoped.LocationId)).CurrentValue!,
                actorUserId,
                actorRole,
                entry.Metadata.ClrType.Name,
                (Guid)entry.Property(nameof(Entity.Id)).CurrentValue!,
                action,
                JsonSerializer.Serialize(changes, Json),
                traceId));
        }
    }

    private static (AuditAction Action, Dictionary<string, object?> Changes) Describe(EntityEntry entry)
    {
        var properties = entry.Properties.Where(IsAudited);

        return entry.State switch
        {
            EntityState.Added => (AuditAction.Created, properties.ToDictionary(p => p.Metadata.Name, p => p.CurrentValue)),
            EntityState.Deleted => (AuditAction.Deleted, properties.ToDictionary(p => p.Metadata.Name, p => p.OriginalValue)),
            _ => (AuditAction.Updated, properties
                .Where(p => p.IsModified && !Equals(p.OriginalValue, p.CurrentValue))
                .ToDictionary(p => p.Metadata.Name, p => (object?)new Change(p.OriginalValue, p.CurrentValue))),
        };
    }

    // The ID and location have their own columns; the concurrency token (xmin) changes on every write.
    private static bool IsAudited(PropertyEntry property) =>
        !property.Metadata.IsPrimaryKey()
        && !property.Metadata.IsConcurrencyToken
        && property.Metadata.Name != nameof(ILocationScoped.LocationId)
        && !IgnoredProperties.Contains(property.Metadata.Name);

    private sealed record Change(
        [property: JsonPropertyName("from")] object? From,
        [property: JsonPropertyName("to")] object? To);
}
