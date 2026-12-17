using MedicalCenter.Application.Doctors;

using Microsoft.AspNetCore.Mvc;

namespace MedicalCenter.Api.Controllers;

/// <summary>The clinic locations: any signed-in user may read them (the patient's search filter, time zones).</summary>
[ApiController]
[Route("locations")]
public sealed class LocationsController(SpecialistService specialists) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType<IReadOnlyList<LocationDto>>(StatusCodes.Status200OK)]
    public async Task<IReadOnlyList<LocationDto>> List(CancellationToken cancellationToken) =>
        await specialists.ListLocationsAsync(cancellationToken);
}
