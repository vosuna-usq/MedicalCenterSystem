using Microsoft.AspNetCore.Cors.Infrastructure;

namespace MedicalCenter.Api.Security;

/// <summary>
/// CORS for the Angular SPA, which is served from its own origin. Only the origins in <c>Cors:AllowedOrigins</c>
/// may call the API from a browser; with none configured, no cross-origin call is allowed. The token travels in the
/// <c>Authorization</c> header, never in a cookie, so credentials stay off and a forged cross-site request carries
/// nothing (ADR-0005).
/// </summary>
internal static class SpaCors
{
    public const string PolicyName = "spa";
    public const string SectionName = "Cors:AllowedOrigins";

    public static IServiceCollection AddSpaCors(this IServiceCollection services, IConfiguration configuration)
    {
        var origins = ReadOrigins(configuration);
        return services.AddCors(options => options.AddPolicy(PolicyName, policy => Configure(policy, origins)));
    }

    /// <summary>
    /// Origins only (scheme, host, port), normalised as browsers send them (lower case, no default port). A path,
    /// query, wildcard or malformed value fails at start-up.
    /// </summary>
    public static string[] ReadOrigins(IConfiguration configuration)
    {
        var origins = configuration.GetSection(SectionName).Get<string[]>() ?? [];
        return [.. origins.Select(Normalise)];
    }

    private static string Normalise(string origin)
    {
        if (!Uri.TryCreate(origin, UriKind.Absolute, out var uri)
            || uri.Scheme is not ("http" or "https")
            || uri.AbsolutePath != "/"
            || uri.Query.Length > 0
            || uri.Fragment.Length > 0
            || !string.IsNullOrEmpty(uri.UserInfo))
        {
            throw new InvalidOperationException($"{SectionName} must hold origins such as https://clinic.example, not '{origin}'.");
        }

        return uri.GetLeftPart(UriPartial.Authority);
    }

    private static void Configure(CorsPolicyBuilder policy, string[] origins) => policy
        .WithOrigins(origins)
        .WithMethods("GET", "POST", "PUT")
        .WithHeaders("Authorization", "Content-Type")
        // A 202 booking answer points at the appointment to follow (ADR-0004).
        .WithExposedHeaders("Location")
        .SetPreflightMaxAge(TimeSpan.FromMinutes(10));
}
