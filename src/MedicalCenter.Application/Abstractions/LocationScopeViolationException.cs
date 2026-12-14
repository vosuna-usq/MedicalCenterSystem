namespace MedicalCenter.Application.Abstractions;

/// <summary>Thrown when a caller tries to write data that belongs to a location outside their scope.</summary>
public sealed class LocationScopeViolationException(Type entityType, Guid locationId)
    : Exception($"Writing {entityType.Name} for location {locationId} is outside the caller's location scope.");
