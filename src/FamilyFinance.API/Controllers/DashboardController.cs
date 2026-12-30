using FamilyFinance.Application.Contracts;
using FamilyFinance.Application.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace FamilyFinance.API.Controllers;

[ApiController]
[Authorize]
[Route("api/dashboard")]
public sealed class DashboardController : ControllerBase
{
    private readonly DashboardService _dashboard;

    public DashboardController(DashboardService dashboard)
    {
        _dashboard = dashboard;
    }

    [HttpGet]
    public async Task<ActionResult<DashboardDto>> Get(
        [FromQuery] int? year,
        [FromQuery] int? month,
        [FromQuery] DateOnly? from,
        [FromQuery] DateOnly? to,
        [FromQuery] Guid? holderUserId,
        [FromQuery] Guid? institutionId,
        [FromQuery] Guid? accountId,
        [FromQuery] Guid? creditCardId,
        [FromQuery] Guid? categoryId,
        [FromQuery] string? view,
        CancellationToken cancellationToken)
        => Ok(await _dashboard.GetAsync(
            new DashboardFilter(year, month, from, to, holderUserId, institutionId, accountId, creditCardId, categoryId, view),
            cancellationToken));
}

[ApiController]
[Authorize]
[Route("api/expenses")]
public sealed class ExpensesController : ControllerBase
{
    private readonly DashboardService _dashboard;

    public ExpensesController(DashboardService dashboard)
    {
        _dashboard = dashboard;
    }

    [HttpGet]
    public async Task<ActionResult<ExpensesAnalysisDto>> Get(
        [FromQuery] string? competenceMonth,
        [FromQuery] Guid? holderUserId,
        [FromQuery] Guid? institutionId,
        [FromQuery] Guid? accountId,
        [FromQuery] Guid? creditCardId,
        [FromQuery] Guid? categoryId,
        CancellationToken cancellationToken)
        => Ok(await _dashboard.GetExpensesAsync(
            competenceMonth,
            new DashboardFilter(null, null, null, null, holderUserId, institutionId, accountId, creditCardId, categoryId),
            cancellationToken));
}
