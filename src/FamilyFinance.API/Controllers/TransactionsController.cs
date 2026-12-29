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

    public TransactionsController(TransactionService transactions)
    {
        _transactions = transactions;
    }

    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<TransactionDto>>> List(
        [FromQuery] DateOnly? from,
        [FromQuery] DateOnly? to,
        [FromQuery] Guid? accountId,
        [FromQuery] Guid? creditCardId,
        [FromQuery] TransactionKind? kind,
        [FromQuery] bool? pendingOnly,
        CancellationToken cancellationToken)
    {
        var filter = new TransactionFilter(from, to, accountId, creditCardId, kind, pendingOnly);
        return Ok(await _transactions.ListAsync(filter, cancellationToken));
    }

    [HttpGet("{id:guid}/trace")]
    public async Task<ActionResult<TransactionTraceDto>> Trace(Guid id, CancellationToken cancellationToken)
        => Ok(await _transactions.TraceAsync(id, cancellationToken));

    [HttpPost("{id:guid}/category")]
    public async Task<ActionResult<TransactionDto>> AssignCategory(
        Guid id,
        AssignCategoryRequest request,
        CancellationToken cancellationToken)
        => Ok(await _transactions.AssignCategoryAsync(id, request, cancellationToken));
}
