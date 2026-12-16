using MedicalCenter.Application.Doctors;

using Microsoft.AspNetCore.Mvc;

namespace MedicalCenter.Api.Controllers;

/// <summary>The shared specialty catalogue: any signed-in user may read it (search filters, doctor forms).</summary>
[ApiController]
[Route("specialties")]
public sealed class SpecialtiesController(SpecialistService specialists) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType<IReadOnlyList<SpecialtyDto>>(StatusCodes.Status200OK)]
    public async Task<IReadOnlyList<SpecialtyDto>> List(CancellationToken cancellationToken) =>
        await specialists.ListSpecialtiesAsync(cancellationToken);
}
