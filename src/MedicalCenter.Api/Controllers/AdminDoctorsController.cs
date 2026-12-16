using System.ComponentModel.DataAnnotations;

using MedicalCenter.Api.Security;
using MedicalCenter.Application.Doctors;
using MedicalCenter.Application.Scheduling;
using MedicalCenter.Domain.Doctors;

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MedicalCenter.Api.Controllers;

/// <summary>
/// Specialist management, week view and days off for a location's administrator. Every route only reaches the
/// administrator's own location: other locations' doctors answer 404 (ADR-0002).
/// </summary>
[ApiController]
[Route("admin/doctors")]
[Authorize(Policy = Policies.AdminOnly)]
[ProducesResponseType(StatusCodes.Status401Unauthorized)]
[ProducesResponseType(StatusCodes.Status403Forbidden)]
public sealed class AdminDoctorsController(SpecialistService specialists, ScheduleService schedule) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType<IReadOnlyList<DoctorDto>>(StatusCodes.Status200OK)]
    public async Task<IReadOnlyList<DoctorDto>> List(CancellationToken cancellationToken) =>
        await specialists.ListAsync(cancellationToken);

    [HttpGet("{doctorId:guid}")]
    [ProducesResponseType<DoctorDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<DoctorDto> Get(Guid doctorId, CancellationToken cancellationToken) =>
        await specialists.GetAsync(doctorId, cancellationToken);

    /// <summary>Registers a specialist at the administrator's location.</summary>
    [HttpPost]
    [ProducesResponseType<DoctorDto>(StatusCodes.Status201Created)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<IActionResult> Create(DoctorRequest request, CancellationToken cancellationToken)
    {
        var doctor = await specialists.CreateAsync(request.ToInput(), cancellationToken);
        return CreatedAtAction(nameof(Get), new { doctorId = doctor.Id }, doctor);
    }

    /// <summary>Edits a specialist. The shift and working days can't change while future slots exist (409).</summary>
    [HttpPut("{doctorId:guid}")]
    [ProducesResponseType<DoctorDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<DoctorDto> Update(Guid doctorId, DoctorRequest request, CancellationToken cancellationToken) =>
        await specialists.UpdateAsync(doctorId, request.ToInput(), cancellationToken);

    /// <summary>The doctor's slots for one clinic-local week (Monday), grouped by day; defaults to this week.</summary>
    [HttpGet("{doctorId:guid}/schedule")]
    [ProducesResponseType<WeekScheduleDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<WeekScheduleDto> Schedule(Guid doctorId, [FromQuery] DateOnly? weekStart, CancellationToken cancellationToken) =>
        await schedule.GetWeekAsync(doctorId, weekStart, cancellationToken);

    [HttpGet("{doctorId:guid}/days-off")]
    [ProducesResponseType<IReadOnlyList<DayOffDto>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IReadOnlyList<DayOffDto>> ListDaysOff(Guid doctorId, CancellationToken cancellationToken) =>
        await schedule.ListDaysOffAsync(doctorId, cancellationToken);

    /// <summary>
    /// BR-05: marks a day off. That date's slots stop being bookable and the appointments on them are cancelled by
    /// the clinic; the response lists them.
    /// </summary>
    [HttpPost("{doctorId:guid}/days-off")]
    [ProducesResponseType<DayOffResult>(StatusCodes.Status201Created)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<IActionResult> MarkDayOff(Guid doctorId, DayOffRequest request, CancellationToken cancellationToken)
    {
        var result = await schedule.MarkDayOffAsync(
            doctorId, new DayOffInput(request.Date!.Value, request.Reason), cancellationToken);
        return CreatedAtAction(nameof(ListDaysOff), new { doctorId }, result);
    }
}

/// <summary>Nullable value types plus [Required], so a missing field is a 400 instead of a silent default.</summary>
public sealed record DoctorRequest(
    [Required, MaxLength(80)] string FirstName,
    [Required, MaxLength(80)] string LastName,
    [Required] Guid? SpecialtyId,
    [Required] Shift? Shift,
    [Required, MinLength(1), MaxLength(6)] DayOfWeek[] WorkingDays,
    bool CoversSundayEmergencies)
{
    internal DoctorInput ToInput() =>
        new(FirstName, LastName, SpecialtyId!.Value, Shift!.Value, WorkingDays, CoversSundayEmergencies);
}

public sealed record DayOffRequest([Required] DateOnly? Date, [MaxLength(250)] string? Reason);
