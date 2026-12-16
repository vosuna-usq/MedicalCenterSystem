using System.ComponentModel.DataAnnotations;

using MedicalCenter.Api.Security;
using MedicalCenter.Application.Scheduling;

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MedicalCenter.Api.Controllers;

[ApiController]
[Route("admin/schedule")]
[Authorize(Policy = Policies.AdminOnly)]
[ProducesResponseType(StatusCodes.Status401Unauthorized)]
[ProducesResponseType(StatusCodes.Status403Forbidden)]
public sealed class AdminScheduleController(ScheduleService schedule) : ControllerBase
{
    /// <summary>
    /// Generates one clinic-local week (Monday to Sunday) of slots for every active doctor at the administrator's
    /// location. Idempotent: running it again only creates missing slots (<c>slotsCreated</c> is then 0).
    /// </summary>
    [HttpPost("generate")]
    [ProducesResponseType<GenerateWeekResult>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<GenerateWeekResult> Generate(GenerateWeekRequest request, CancellationToken cancellationToken) =>
        await schedule.GenerateWeekAsync(request.WeekStart!.Value, cancellationToken);
}

/// <param name="WeekStart">The Monday of the week, as a clinic-local date (yyyy-MM-dd).</param>
public sealed record GenerateWeekRequest([Required] DateOnly? WeekStart);
