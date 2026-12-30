using FamilyFinance.Application.Contracts;
using FamilyFinance.Application.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace FamilyFinance.API.Controllers;

[ApiController]
[Authorize]
[Route("api/cards")]
public sealed class InvoicesController : ControllerBase
{
    private readonly InvoiceService _invoices;

    public InvoicesController(InvoiceService invoices)
    {
        _invoices = invoices;
    }

    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<CardOverviewDto>>> List(CancellationToken cancellationToken)
        => Ok(await _invoices.ListCardsAsync(cancellationToken));

    [HttpGet("invoices/{id:guid}")]
    public async Task<ActionResult<CreditCardInvoiceDto>> Invoice(Guid id, CancellationToken cancellationToken)
        => Ok(await _invoices.GetInvoiceAsync(id, cancellationToken));

    [HttpGet("installments")]
    public async Task<ActionResult<IReadOnlyList<InstallmentProjectionDto>>> Installments(CancellationToken cancellationToken)
        => Ok(await _invoices.ListProjectionsAsync(cancellationToken));
}
