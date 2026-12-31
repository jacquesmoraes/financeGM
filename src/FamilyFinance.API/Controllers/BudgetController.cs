using FamilyFinance.Application.Contracts;
using FamilyFinance.Application.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace FamilyFinance.API.Controllers;

[ApiController]
[Authorize]
[Route("api/budget")]
public sealed class BudgetController : ControllerBase
{
    private readonly BudgetService _budget;

    public BudgetController(BudgetService budget)
    {
        _budget = budget;
    }

    [HttpGet]
    public async Task<ActionResult<BudgetOverviewDto>> Get([FromQuery] string? competenceMonth, CancellationToken cancellationToken)
        => Ok(await _budget.GetAsync(competenceMonth, cancellationToken));

    [HttpPut]
    public async Task<ActionResult<BudgetOverviewDto>> Save(UpsertBudgetRequest request, CancellationToken cancellationToken)
        => Ok(await _budget.UpsertAsync(request, cancellationToken));
}
