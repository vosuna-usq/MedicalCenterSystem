using System.ComponentModel.DataAnnotations;

using MedicalCenter.Api.Security;
using MedicalCenter.Application.Appointments;

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MedicalCenter.Api.Controllers;

/// <summary>
/// A patient's search, bookings and cancellations. The patient always comes from the token: no route takes a
/// patient id, and another patient's appointment answers 404 (BR-08, OI-06).
/// </summary>
[ApiController]
[Authorize(Policy = Policies.PatientOnly)]
[ProducesResponseType(StatusCodes.Status401Unauthorized)]
[ProducesResponseType(StatusCodes.Status403Forbidden)]
public sealed class AppointmentsController(AppointmentService appointments) : ControllerBase
{
    /// <summary>
    /// Free slots at any location. Every filter is optional; dates are clinic-local (default: the next 7 days,
    /// at most 31 days per search).
    /// </summary>
    [HttpGet("slots")]
    [ProducesResponseType<PagedResult<AvailableSlotDto>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<PagedResult<AvailableSlotDto>> SearchSlots([FromQuery] SlotSearchRequest request, CancellationToken cancellationToken) =>
        await appointments.SearchSlotsAsync(
            new SlotSearchCriteria(
                request.LocationId, request.SpecialtyId, request.DoctorId, request.From, request.To, request.Page, request.PageSize),
            cancellationToken);

    /// <summary>
    /// Books a slot. The slot is held while insurance eligibility is checked (ADR-0004), so the answer is
    /// <c>202 Accepted</c> with status <c>PendingEligibility</c>; follow <c>Location</c> for the outcome.
    /// <c>409</c> if another patient holds the slot.
    /// </summary>
    [HttpPost("appointments")]
    [ProducesResponseType<AppointmentDto>(StatusCodes.Status202Accepted)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<IActionResult> Book(BookingRequest request, CancellationToken cancellationToken)
    {
        var appointment = await appointments.BookAsync(request.SlotId!.Value, cancellationToken);
        return AcceptedAtAction(nameof(Get), new { appointmentId = appointment.Id }, appointment);
    }

    /// <summary>The signed-in patient's appointments, newest first.</summary>
    [HttpGet("appointments/mine")]
    [ProducesResponseType<PagedResult<AppointmentDto>>(StatusCodes.Status200OK)]
    public async Task<PagedResult<AppointmentDto>> ListMine([FromQuery] PageRequest request, CancellationToken cancellationToken) =>
        await appointments.ListMineAsync(request.Page, request.PageSize, cancellationToken);

    [HttpGet("appointments/{appointmentId:guid}")]
    [ProducesResponseType<AppointmentDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<AppointmentDto> Get(Guid appointmentId, CancellationToken cancellationToken) =>
        await appointments.GetMineAsync(appointmentId, cancellationToken);

    /// <summary>BR-04: cancels the patient's own future appointment; the slot is bookable again at once.</summary>
    [HttpPost("appointments/{appointmentId:guid}/cancel")]
    [ProducesResponseType<AppointmentDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<AppointmentDto> Cancel(Guid appointmentId, CancellationToken cancellationToken) =>
        await appointments.CancelAsync(appointmentId, cancellationToken);
}

public sealed record BookingRequest([Required] Guid? SlotId);

public sealed record SlotSearchRequest(
    Guid? LocationId,
    Guid? SpecialtyId,
    Guid? DoctorId,
    DateOnly? From,
    DateOnly? To,
    [Range(1, 1000)] int Page = 1,
    [Range(1, AppointmentService.MaxPageSize)] int PageSize = 20);

public sealed record PageRequest(
    [Range(1, 1000)] int Page = 1,
    [Range(1, AppointmentService.MaxPageSize)] int PageSize = 20);
