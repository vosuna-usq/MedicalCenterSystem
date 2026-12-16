using MedicalCenter.Api.Security;
using MedicalCenter.Application.Appointments;

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MedicalCenter.Api.Controllers;

/// <summary>BR-08: a doctor's own schedule. The doctor comes from the token; there is no doctor id to pass.</summary>
[ApiController]
[Route("doctor/schedule")]
[Authorize(Policy = Policies.DoctorOnly)]
[ProducesResponseType(StatusCodes.Status401Unauthorized)]
[ProducesResponseType(StatusCodes.Status403Forbidden)]
public sealed class DoctorScheduleController(DoctorAgendaService agenda) : ControllerBase
{
    /// <summary>One clinic-local week (Monday; default this week) grouped by day, with each slot's appointment.</summary>
    [HttpGet]
    [ProducesResponseType<DoctorWeekDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<DoctorWeekDto> Week([FromQuery] DateOnly? weekStart, CancellationToken cancellationToken) =>
        await agenda.GetMyWeekAsync(weekStart, cancellationToken);
}
