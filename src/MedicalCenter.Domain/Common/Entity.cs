namespace MedicalCenter.Domain.Common;

/// <summary>Base type for aggregate roots and entities. Ids are UUIDv7 (time-ordered) for index locality.</summary>
public abstract class Entity
{
    public Guid Id { get; protected init; } = Guid.CreateVersion7();
}
