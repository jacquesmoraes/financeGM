using FamilyFinance.Application.Contracts;
using FamilyFinance.Application.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace FamilyFinance.API.Controllers;

[ApiController]
[Authorize]
[Route("api/monthly-close")]
public sealed class MonthlyCloseController : ControllerBase
{
    private readonly MonthlyCloseService _closes;

    public MonthlyCloseController(MonthlyCloseService closes)
    {
        _closes = closes;
    }

    [HttpGet]
    public async Task<ActionResult<MonthlyCloseDto>> Get([FromQuery] string? competenceMonth, CancellationToken cancellationToken)
        => Ok(await _closes.GetAsync(competenceMonth, cancellationToken));

    [HttpPost("{competenceMonth}/close")]
    public async Task<ActionResult<MonthlyCloseDto>> Close(string competenceMonth, CancellationToken cancellationToken)
        => Ok(await _closes.CloseAsync(competenceMonth, cancellationToken));

    [HttpPost("{competenceMonth}/reopen")]
    public async Task<ActionResult<MonthlyCloseDto>> Reopen(string competenceMonth, CancellationToken cancellationToken)
        => Ok(await _closes.ReopenAsync(competenceMonth, cancellationToken));

    [HttpPost("{competenceMonth}/confirm-coverage")]
    public async Task<ActionResult<MonthlyCloseDto>> ConfirmCoverage(
        string competenceMonth,
        ConfirmCoverageRequest request,
        CancellationToken cancellationToken)
        => Ok(await _closes.ConfirmCoverageAsync(competenceMonth, request, cancellationToken));

    [HttpPost("{competenceMonth}/revert-coverage")]
    public async Task<ActionResult<MonthlyCloseDto>> RevertCoverage(
        string competenceMonth,
        RevertCoverageRequest request,
        CancellationToken cancellationToken)
        => Ok(await _closes.RevertCoverageAsync(competenceMonth, request, cancellationToken));
}
