namespace MedicalCenter.Domain.Common;

/// <summary>A business rule was violated. <see cref="Code"/> is stable and safe to return to clients.</summary>
public sealed class DomainException(string code, string message) : Exception(message)
{
    public string Code { get; } = code;
}
