namespace MedicalCenter.Application.Common;

/// <summary>
/// The request is valid but clashes with the current state (a duplicate, or data that would be left inconsistent).
/// <see cref="Code"/> is stable and safe to return to clients. Mapped to 409.
/// </summary>
public sealed class ConflictException(string code, string message) : Exception(message)
{
    public string Code { get; } = code;
}
