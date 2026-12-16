using System.ComponentModel.DataAnnotations;

using MedicalCenter.Api.Security;
using MedicalCenter.Application.Appointments;
using MedicalCenter.Domain.Appointments;

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MedicalCenter.Api.Controllers;

/// <summary>The administrator's location's appointments. Other locations' appointments answer 404 (ADR-0002).</summary>
[ApiController]
[Route("admin/appointments")]
[Authorize(Policy = Policies.AdminOnly)]
[ProducesResponseType(StatusCodes.Status401Unauthorized)]
[ProducesResponseType(StatusCodes.Status403Forbidden)]
public sealed class AdminAppointmentsController(AppointmentService appointments) : ControllerBase
{
    /// <summary>Filtered by clinic-local dates (default: the next 7 days, at most 31), doctor and status.</summary>
    [HttpGet]
    [ProducesResponseType<PagedResult<AppointmentDto>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<PagedResult<AppointmentDto>> List([FromQuery] LocationAppointmentsRequest request, CancellationToken cancellationToken) =>
        await appointments.ListForLocationAsync(
            new LocationAppointmentsCriteria(request.From, request.To, request.DoctorId, request.Status, request.Page, request.PageSize),
            cancellationToken);

    /// <summary>BR-06: marks a confirmed appointment that has started as completed.</summary>
    [HttpPost("{appointmentId:guid}/complete")]
    [ProducesResponseType<AppointmentDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<AppointmentDto> Complete(Guid appointmentId, CancellationToken cancellationToken) =>
        await appointments.CompleteAsync(appointmentId, cancellationToken);
}

public sealed record LocationAppointmentsRequest(
    DateOnly? From,
    DateOnly? To,
    Guid? DoctorId,
    AppointmentStatus? Status,
    [Range(1, 1000)] int Page = 1,
    [Range(1, AppointmentService.MaxPageSize)] int PageSize = 50);
