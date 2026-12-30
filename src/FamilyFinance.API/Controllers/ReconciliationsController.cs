using FamilyFinance.Application.Contracts;
using FamilyFinance.Application.Services;
using FamilyFinance.Core.Enums;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace FamilyFinance.API.Controllers;

[ApiController]
[Authorize]
[Route("api/reconciliations")]
public sealed class ReconciliationsController : ControllerBase
{
    private readonly ReconciliationService _reconciliations;
    private readonly InvoiceService _invoices;
    private readonly ContributionReviewService _contributions;

    public ReconciliationsController(
        ReconciliationService reconciliations,
        InvoiceService invoices,
        ContributionReviewService contributions)
    {
        _reconciliations = reconciliations;
        _invoices = invoices;
        _contributions = contributions;
    }

    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<ReconciliationDto>>> List(CancellationToken cancellationToken)
        => Ok(await _reconciliations.ListAsync(cancellationToken));

    [HttpPost("suggest")]
    public async Task<ActionResult<IReadOnlyList<ReconciliationDto>>> Suggest(CancellationToken cancellationToken)
        => Ok(await _reconciliations.SuggestAsync(cancellationToken));

    [HttpPost("{id:guid}/confirm")]
    public async Task<ActionResult<ReconciliationDto>> Confirm(Guid id, CancellationToken cancellationToken)
    {
        var result = await _reconciliations.ConfirmAsync(id, cancellationToken);
        await RebuildAsync(cancellationToken);
        return Ok(result);
    }

    [HttpPost("{id:guid}/reject")]
    public async Task<ActionResult<ReconciliationDto>> Reject(Guid id, CancellationToken cancellationToken)
        => Ok(await _reconciliations.RejectAsync(id, cancellationToken));

    [HttpPost("{id:guid}/undo")]
    public async Task<ActionResult<ReconciliationDto>> Undo(Guid id, CancellationToken cancellationToken)
    {
        var result = await _reconciliations.UndoAsync(id, cancellationToken);
        await RebuildAsync(cancellationToken);
        return Ok(result);
    }

    [HttpPost("manual")]
    public async Task<IActionResult> Manual(ManualReconciliationRequest request, CancellationToken cancellationToken)
    {
        await _reconciliations.LinkManualAsync(request.LeftTransactionId, request.RightTransactionId, request.Kind, request.Amount, cancellationToken);
        await RebuildAsync(cancellationToken);
        return NoContent();
    }

    private async Task RebuildAsync(CancellationToken cancellationToken)
    {
        await _invoices.RebuildAsync(cancellationToken);
        await _contributions.RefreshAsync(cancellationToken);
    }
}

public sealed record ManualReconciliationRequest(Guid LeftTransactionId, Guid RightTransactionId, ReconciliationKind Kind, decimal? Amount = null);
