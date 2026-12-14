namespace MedicalCenter.Infrastructure.Persistence.Seed;

/// <summary>Stable IDs for seeded reference data, so tests, the load test and docs can refer to them.</summary>
public static class SeedIds
{
    public static readonly Guid CentralLocation = Guid.Parse("0193f000-0000-7000-8000-000000000001");
    public static readonly Guid NorthLocation = Guid.Parse("0193f000-0000-7000-8000-000000000002");
    public static readonly Guid WestLocation = Guid.Parse("0193f000-0000-7000-8000-000000000003");

    public static readonly Guid Cardiology = Guid.Parse("0193f000-0000-7000-8000-000000000101");
    public static readonly Guid Dermatology = Guid.Parse("0193f000-0000-7000-8000-000000000102");
    public static readonly Guid Pediatrics = Guid.Parse("0193f000-0000-7000-8000-000000000103");
    public static readonly Guid GeneralMedicine = Guid.Parse("0193f000-0000-7000-8000-000000000104");
    public static readonly Guid Orthopedics = Guid.Parse("0193f000-0000-7000-8000-000000000105");
    public static readonly Guid Gynecology = Guid.Parse("0193f000-0000-7000-8000-000000000106");
}
