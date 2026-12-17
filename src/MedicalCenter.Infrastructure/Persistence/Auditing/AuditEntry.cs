namespace MedicalCenter.Infrastructure.Persistence.Auditing;

/// <summary>
/// OI-28: one change to an audited record (a doctor, a day off, an appointment), written by
/// <see cref="Interceptors.AuditSaveChangesInterceptor"/> in the same transaction as the change itself. Append-only:
/// the API's database role may only insert, and a trigger refuses updates and deletes for every role.
/// </summary>
public sealed class AuditEntry
{
    private AuditEntry() { }

    internal AuditEntry(
        DateTimeOffset occurredAtUtc,
        Guid locationId,
        Guid? actorUserId,
        string actorRole,
        string entityType,
        Guid entityId,
        AuditAction action,
        string changes,
        string? traceId)
    {
        OccurredAtUtc = occurredAtUtc;
        LocationId = locationId;
        ActorUserId = actorUserId;
        ActorRole = actorRole;
        EntityType = entityType;
        EntityId = entityId;
        Action = action;
        Changes = changes;
        TraceId = traceId;
    }

    public Guid Id { get; private init; } = Guid.CreateVersion7();
    public DateTimeOffset OccurredAtUtc { get; private set; }

    /// <summary>The location the changed record belongs to.</summary>
    public Guid LocationId { get; private set; }

    /// <summary>The signed-in account that made the change; null for the system (seeding, background workers).</summary>
    public Guid? ActorUserId { get; private set; }

    /// <summary><c>Patient</c>, <c>Doctor</c>, <c>Administrator</c> or <c>System</c>.</summary>
    public string ActorRole { get; private set; } = null!;

    /// <summary>The changed record's type, for example <c>Appointment</c>.</summary>
    public string EntityType { get; private set; } = null!;

    public Guid EntityId { get; private set; }
    public AuditAction Action { get; private set; }

    /// <summary>
    /// JSON. Created: the new values. Updated: <c>{"Property": {"from": …, "to": …}}</c> for each changed property.
    /// Deleted: the last values.
    /// </summary>
    public string Changes { get; private set; } = null!;

    /// <summary>The W3C trace ID of the request or worker pass, to find the matching log lines.</summary>
    public string? TraceId { get; private set; }
}

public enum AuditAction
{
    Created = 1,
    Updated = 2,
    Deleted = 3,
}
