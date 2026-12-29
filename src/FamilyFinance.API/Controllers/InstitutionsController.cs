using FamilyFinance.Application.Contracts;
using FamilyFinance.Application.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace FamilyFinance.API.Controllers;

[ApiController]
[Authorize]
[Route("api/institutions")]
public sealed class InstitutionsController : ControllerBase
{
    private readonly InstitutionService _institutionService;

    public InstitutionsController(InstitutionService institutionService)
    {
        _institutionService = institutionService;
    }

    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<InstitutionDto>>> List(CancellationToken cancellationToken)
    {
        return Ok(await _institutionService.ListAsync(cancellationToken));
    }

    [HttpPost]
    public async Task<ActionResult<InstitutionDto>> Create(UpsertInstitutionRequest request, CancellationToken cancellationToken)
    {
        return Ok(await _institutionService.CreateAsync(request, cancellationToken));
    }

    [HttpPut("{id:guid}")]
    public async Task<ActionResult<InstitutionDto>> Update(Guid id, UpsertInstitutionRequest request, CancellationToken cancellationToken)
    {
        return Ok(await _institutionService.UpdateAsync(id, request, cancellationToken));
    }
}
