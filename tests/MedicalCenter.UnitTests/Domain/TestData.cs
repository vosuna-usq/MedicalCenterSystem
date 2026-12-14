using MedicalCenter.Domain.Scheduling;

namespace MedicalCenter.UnitTests.Domain;

internal static class TestData
{
    public static readonly DateTimeOffset Now = new(2026, 12, 14, 15, 0, 0, TimeSpan.Zero);
    public static readonly Guid LocationId = Guid.CreateVersion7();
    public static readonly Guid DoctorId = Guid.CreateVersion7();
    public static readonly Guid PatientId = Guid.CreateVersion7();

    public static Slot SlotStartingIn(TimeSpan fromNow) =>
        new(LocationId, DoctorId, Now + fromNow, DateOnly.FromDateTime((Now + fromNow).UtcDateTime));
}
