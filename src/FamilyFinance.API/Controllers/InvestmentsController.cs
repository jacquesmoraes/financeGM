using FamilyFinance.Application.Contracts;
using FamilyFinance.Application.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace FamilyFinance.API.Controllers;

[ApiController]
[Authorize]
[Route("api/investments")]
public sealed class InvestmentsController : ControllerBase
{
    private readonly InvestmentPortfolioService _investments;

    public InvestmentsController(InvestmentPortfolioService investments)
    {
        _investments = investments;
    }

    [HttpGet]
    public async Task<ActionResult<InvestmentOverviewDto>> Get([FromQuery] DateOnly? asOf, CancellationToken cancellationToken)
        => Ok(await _investments.GetAsync(asOf, cancellationToken));

    [HttpGet("positions/history")]
    public async Task<ActionResult<IReadOnlyList<PositionSnapshotHistoryDto>>> History(CancellationToken cancellationToken)
        => Ok(await _investments.GetHistoryAsync(cancellationToken));

    [HttpPost("positions/{snapshotId:guid}/validate-completeness")]
    public async Task<IActionResult> ValidateCompleteness(
        Guid snapshotId,
        ValidatePositionCompletenessRequest request,
        CancellationToken cancellationToken)
    {
        await _investments.ValidateCompletenessAsync(snapshotId, request, cancellationToken);
        return NoContent();
    }
}
