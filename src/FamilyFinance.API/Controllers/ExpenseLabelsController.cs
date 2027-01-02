using FamilyFinance.Application.Contracts;
using FamilyFinance.Application.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace FamilyFinance.API.Controllers;

[ApiController]
[Authorize]
[Route("api/expense-labels")]
public sealed class ExpenseLabelsController : ControllerBase
{
    private readonly ExpenseLabelService _labels;

    public ExpenseLabelsController(ExpenseLabelService labels)
    {
        _labels = labels;
    }

    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<ExpenseLabelDto>>> List(CancellationToken cancellationToken)
        => Ok(await _labels.ListAsync(cancellationToken));

    [HttpPost]
    public async Task<ActionResult<ExpenseLabelDto>> Create(UpsertExpenseLabelRequest request, CancellationToken cancellationToken)
        => Ok(await _labels.CreateAsync(request, cancellationToken));

    [HttpPut("{id:guid}")]
    public async Task<ActionResult<ExpenseLabelDto>> Update(Guid id, UpsertExpenseLabelRequest request, CancellationToken cancellationToken)
        => Ok(await _labels.UpdateAsync(id, request, cancellationToken));

    [HttpDelete("{id:guid}")]
    public async Task<IActionResult> Delete(Guid id, CancellationToken cancellationToken)
    {
        await _labels.DeleteAsync(id, cancellationToken);
        return NoContent();
    }
}
