namespace MedicalCenter.Application.Common;

/// <summary>
/// The resource does not exist <b>for this caller</b>. Rows of another location are filtered out before this is
/// decided, so "not yours" and "doesn't exist" give the same answer (ADR-0002). Mapped to 404.
/// </summary>
public sealed class NotFoundException(string resource) : Exception($"{resource} was not found.")
{
    public string Resource { get; } = resource;
}
