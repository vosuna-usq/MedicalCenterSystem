namespace MedicalCenter.Domain.Common;

/// <summary>
/// Marks data owned by a single clinic location. Every implementation is filtered by the caller's
/// location scope in EF Core and protected by Postgres row-level security (ADR-0002).
/// </summary>
public interface ILocationScoped
{
    Guid LocationId { get; }
}
