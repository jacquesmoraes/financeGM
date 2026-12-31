using FamilyFinance.Application.Contracts;
using FamilyFinance.Application.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace FamilyFinance.API.Controllers;

[ApiController]
[Authorize]
[Route("api/goals")]
public sealed class GoalsController : ControllerBase
{
    private readonly GoalService _goals;

    public GoalsController(GoalService goals)
    {
        _goals = goals;
    }

    [HttpGet]
    public async Task<ActionResult<GoalOverviewDto>> Get([FromQuery] int? year, [FromQuery] int? month, CancellationToken cancellationToken)
        => Ok(await _goals.GetAsync(year, month, cancellationToken));

    [HttpPost]
    public async Task<ActionResult<GoalDto>> Create(UpsertGoalRequest request, CancellationToken cancellationToken)
        => Ok(await _goals.CreateAsync(request, cancellationToken));

    [HttpPut("{id:guid}")]
    public async Task<ActionResult<GoalDto>> Update(Guid id, UpsertGoalRequest request, CancellationToken cancellationToken)
        => Ok(await _goals.UpdateAsync(id, request, cancellationToken));

    [HttpPost("{id:guid}/progress")]
    public async Task<ActionResult<GoalDto>> AddProgress(Guid id, UpsertGoalProgressRequest request, CancellationToken cancellationToken)
        => Ok(await _goals.AddProgressAsync(id, request, cancellationToken));
}
