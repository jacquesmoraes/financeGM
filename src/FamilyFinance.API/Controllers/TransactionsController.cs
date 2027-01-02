using FamilyFinance.Application.Contracts;
using FamilyFinance.Application.Services;
using FamilyFinance.Core.Enums;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace FamilyFinance.API.Controllers;

[ApiController]
[Authorize]
[Route("api/transactions")]
public sealed class TransactionsController : ControllerBase
{
    private readonly TransactionService _transactions;
    private readonly InvoiceService _invoices;
    private readonly ContributionReviewService _contributions;
    private readonly ReconciliationService _reconciliations;
    private readonly ExpenseLabelService _labels;

    public TransactionsController(
        TransactionService transactions,
        InvoiceService invoices,
        ContributionReviewService contributions,
        ReconciliationService reconciliations,
        ExpenseLabelService labels)
    {
        _transactions = transactions;
        _invoices = invoices;
        _contributions = contributions;
        _reconciliations = reconciliations;
        _labels = labels;
    }

    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<TransactionDto>>> List(
        [FromQuery] DateOnly? from,
        [FromQuery] DateOnly? to,
        [FromQuery] Guid? accountId,
        [FromQuery] Guid? creditCardId,
        [FromQuery] TransactionKind? kind,
        [FromQuery] bool? pendingOnly,
        [FromQuery] Guid? categoryId,
        [FromQuery] Guid? institutionId,
        [FromQuery] Guid? holderUserId,
        [FromQuery] string? search,
        [FromQuery] string? competenceMonth,
        [FromQuery] string? cashFlow,
        [FromQuery] string? competenceFrom,
        [FromQuery] string? competenceTo,
        CancellationToken cancellationToken)
    {
        var filter = new TransactionFilter(
            from,
            to,
            accountId,
            creditCardId,
            kind,
            pendingOnly,
            categoryId,
            institutionId,
            holderUserId,
            search,
            competenceMonth,
            cashFlow,
            competenceFrom,
            competenceTo);
        return Ok(await _transactions.ListAsync(filter, cancellationToken));
    }

    [HttpPost]
    public async Task<ActionResult<TransactionDto>> Create(
        CreateManualExpenseRequest request,
        CancellationToken cancellationToken)
    {
        var created = await _transactions.CreateManualExpenseAsync(request, cancellationToken);
        await _invoices.RebuildAsync(cancellationToken);
        await _contributions.RefreshAsync(cancellationToken);
        return Ok(created);
    }

    [HttpDelete("{id:guid}")]
    public async Task<IActionResult> Delete(Guid id, CancellationToken cancellationToken)
    {
        await _transactions.DeleteManualExpenseAsync(id, cancellationToken);
        await _invoices.RebuildAsync(cancellationToken);
        await _contributions.RefreshAsync(cancellationToken);
        return NoContent();
    }

    [HttpGet("{id:guid}/trace")]
    public async Task<ActionResult<TransactionTraceDto>> Trace(Guid id, CancellationToken cancellationToken)
        => Ok(await _transactions.TraceAsync(id, cancellationToken));

    [HttpGet("{id:guid}/similar")]
    public async Task<ActionResult<SimilarTransactionsDto>> Similar(Guid id, CancellationToken cancellationToken)
        => Ok(await _transactions.CountSimilarAsync(id, cancellationToken));

    [HttpGet("{id:guid}/similar-labels")]
    public async Task<ActionResult<int>> SimilarLabels(Guid id, CancellationToken cancellationToken)
        => Ok(await _labels.CountSimilarAsync(id, cancellationToken));

    [HttpPost("{id:guid}/labels")]
    public async Task<ActionResult<TransactionDto>> AssignLabels(
        Guid id,
        AssignTransactionLabelsRequest request,
        CancellationToken cancellationToken)
    {
        await _labels.AssignAsync(id, request, cancellationToken);
        return Ok((await _transactions.ListAsync(new TransactionFilter(null, null, null, null, null), cancellationToken))
            .First(x => x.Id == id));
    }

    [HttpPost("{id:guid}/category")]
    public async Task<ActionResult<TransactionDto>> AssignCategory(
        Guid id,
        AssignCategoryRequest request,
        CancellationToken cancellationToken)
    {
        var updated = await _transactions.AssignCategoryAsync(id, request, cancellationToken);
        await _contributions.RefreshAsync(cancellationToken);
        return Ok(updated);
    }

    [HttpPost("{id:guid}/kind")]
    public async Task<ActionResult<TransactionDto>> AssignKind(
        Guid id,
        AssignKindRequest request,
        CancellationToken cancellationToken)
    {
        var updated = await _transactions.AssignKindAsync(id, request, cancellationToken);
        await _invoices.RebuildAsync(cancellationToken);
        await _contributions.RefreshAsync(cancellationToken);
        await _reconciliations.SuggestAsync(cancellationToken);
        return Ok(updated);
    }
}
