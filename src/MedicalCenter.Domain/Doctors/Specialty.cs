using MedicalCenter.Domain.Common;

namespace MedicalCenter.Domain.Doctors;

/// <summary>Shared catalogue across locations (not location-scoped).</summary>
public sealed class Specialty : Entity
{
    private Specialty() { }

    public Specialty(Guid id, string name)
    {
        Id = id;
        Name = name;
    }

    public string Name { get; private set; } = null!;
}
