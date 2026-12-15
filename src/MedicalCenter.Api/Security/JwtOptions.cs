using System.ComponentModel.DataAnnotations;

namespace MedicalCenter.Api.Security;

/// <summary>
/// Token settings (ADR-0005), bound from the <c>Jwt</c> section. The signing key comes from the environment
/// (<c>Jwt__SigningKey</c>, filled from the git-ignored <c>.env</c>); the API refuses to start without a valid one.
/// </summary>
internal sealed class JwtOptions : IValidatableObject
{
    public const string SectionName = "Jwt";

    /// <summary>HMAC-SHA256 needs a key at least as long as its 256-bit output.</summary>
    public const int MinimumKeyBytes = 32;

    [Required]
    public string Issuer { get; set; } = "medical-center-api";

    [Required]
    public string Audience { get; set; } = "medical-center";

    /// <summary>Base64-encoded random bytes, e.g. <c>openssl rand -base64 48</c>.</summary>
    [Required]
    public string SigningKey { get; set; } = string.Empty;

    [Range(1, 24 * 60)]
    public int LifetimeMinutes { get; set; } = 60;

    public byte[] SigningKeyBytes() => Convert.FromBase64String(SigningKey);

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        var buffer = new byte[SigningKey.Length];
        if (!Convert.TryFromBase64String(SigningKey, buffer, out var length) || length < MinimumKeyBytes)
        {
            yield return new ValidationResult(
                $"Jwt:SigningKey must be base64 encoding at least {MinimumKeyBytes} random bytes.",
                [nameof(SigningKey)]);
        }
    }
}
