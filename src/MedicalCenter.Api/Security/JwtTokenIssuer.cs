using System.Globalization;
using System.Security.Claims;

using MedicalCenter.Application.Authentication;

using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace MedicalCenter.Api.Security;

/// <summary>Issues the HMAC-SHA256 access token (ADR-0005). Validation lives in the JwtBearer setup in Program.</summary>
internal sealed class JwtTokenIssuer(IOptions<JwtOptions> options, TimeProvider clock) : ITokenIssuer
{
    private static readonly JsonWebTokenHandler Handler = new();

    public AccessToken Issue(AuthenticatedUser user)
    {
        var settings = options.Value;
        var now = clock.GetUtcNow();
        var expires = now.AddMinutes(settings.LifetimeMinutes);

        var claims = new List<Claim>
        {
            new(JwtRegisteredClaimNames.Sub, user.UserId.ToString()),
            new(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString()),
            new(AppClaims.Role, user.Role.ToString()),
        };
        AddOptional(claims, AppClaims.LocationId, user.LocationId);
        AddOptional(claims, AppClaims.DoctorId, user.DoctorId);
        AddOptional(claims, AppClaims.PatientId, user.PatientId);

        var token = Handler.CreateToken(new SecurityTokenDescriptor
        {
            Issuer = settings.Issuer,
            Audience = settings.Audience,
            Subject = new ClaimsIdentity(claims),
            IssuedAt = now.UtcDateTime,
            NotBefore = now.UtcDateTime,
            Expires = expires.UtcDateTime,
            SigningCredentials = new SigningCredentials(
                new SymmetricSecurityKey(settings.SigningKeyBytes()), SecurityAlgorithms.HmacSha256),
        });

        return new AccessToken(token, expires);
    }

    private static void AddOptional(List<Claim> claims, string type, Guid? value)
    {
        if (value is { } id)
        {
            claims.Add(new Claim(type, id.ToString("D", CultureInfo.InvariantCulture)));
        }
    }
}
