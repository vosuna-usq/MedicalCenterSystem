using System.ComponentModel.DataAnnotations;
using System.Threading.RateLimiting;

using Microsoft.AspNetCore.RateLimiting;

namespace MedicalCenter.Api.Security;

/// <summary>
/// Slows password guessing on <c>POST /auth/login</c> (ADR-0005): a fixed window per client IP address.
/// Limits come from the <c>LoginRateLimit</c> section (<c>LoginRateLimit__*</c> in compose) so tests and the
/// load test can raise them. Validated at start-up: a zero limit would otherwise fail on the first login.
/// </summary>
internal sealed class LoginRateLimit
{
    public const string PolicyName = "login";
    public const string SectionName = "LoginRateLimit";

    [Range(1, 100_000)]
    public int PermitLimit { get; set; } = 10;

    [Range(1, 3600)]
    public int WindowSeconds { get; set; } = 60;

    public static void AddPolicy(RateLimiterOptions options, LoginRateLimit limits)
    {
        options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
        options.AddPolicy(PolicyName, context => RateLimitPartition.GetFixedWindowLimiter(
            // Direct connections only for now: behind a reverse proxy this needs ForwardedHeaders first (OI-07).
            context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = limits.PermitLimit,
                Window = TimeSpan.FromSeconds(limits.WindowSeconds),
                QueueLimit = 0,
            }));
    }
}
