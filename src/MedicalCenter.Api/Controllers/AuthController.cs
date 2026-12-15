using System.ComponentModel.DataAnnotations;

using MedicalCenter.Api.Security;
using MedicalCenter.Application.Abstractions;
using MedicalCenter.Application.Authentication;

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace MedicalCenter.Api.Controllers;

[ApiController]
[Route("auth")]
public sealed class AuthController(LoginService loginService, ICurrentUser currentUser) : ControllerBase
{
    /// <summary>Exchanges e-mail and password for a bearer token (ADR-0005).</summary>
    [HttpPost("login")]
    [AllowAnonymous]
    [EnableRateLimiting(LoginRateLimit.PolicyName)]
    [ProducesResponseType<LoginResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status429TooManyRequests)]
    public async Task<IActionResult> Login(LoginRequest request, CancellationToken cancellationToken)
    {
        var token = await loginService.LoginAsync(request.Email, request.Password, cancellationToken);

        // One answer for an unknown e-mail, a wrong password and a disabled account.
        return token is null
            ? Problem(title: "Invalid e-mail or password.", statusCode: StatusCodes.Status401Unauthorized)
            : Ok(new LoginResponse(token.Token, "Bearer", token.ExpiresAtUtc));
    }

    /// <summary>The caller as the API sees them: used by the SPA after sign-in and by the smoke test.</summary>
    [HttpGet("me")]
    [ProducesResponseType<MeResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public ActionResult<MeResponse> Me() => new MeResponse(
        currentUser.UserId,
        currentUser.Role?.ToString(),
        currentUser.LocationId,
        currentUser.DoctorId,
        currentUser.PatientId);
}

public sealed record LoginRequest(
    [Required, EmailAddress, MaxLength(254)] string Email,
    // A cap keeps an attacker from making us hash megabytes per request.
    [Required, MaxLength(128)] string Password);

public sealed record LoginResponse(string AccessToken, string TokenType, DateTimeOffset ExpiresAtUtc);

public sealed record MeResponse(Guid? UserId, string? Role, Guid? LocationId, Guid? DoctorId, Guid? PatientId);
