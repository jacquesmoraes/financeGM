using FamilyFinance.Application.Contracts;
using FamilyFinance.Application.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace FamilyFinance.API.Controllers;

[ApiController]
[Authorize]
[Route("api/credit-cards")]
public sealed class CreditCardsController : ControllerBase
{
    private readonly CreditCardService _creditCardService;

    public CreditCardsController(CreditCardService creditCardService)
    {
        _creditCardService = creditCardService;
    }

    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<CreditCardDto>>> List(
        [FromQuery] Guid? holderUserId,
        [FromQuery] Guid? institutionId,
        CancellationToken cancellationToken)
    {
        return Ok(await _creditCardService.ListAsync(new CreditCardFilter(holderUserId, institutionId), cancellationToken));
    }

    [HttpPost]
    public async Task<ActionResult<CreditCardDto>> Create(UpsertCreditCardRequest request, CancellationToken cancellationToken)
    {
        return Ok(await _creditCardService.CreateAsync(request, cancellationToken));
    }

    [HttpPut("{id:guid}")]
    public async Task<ActionResult<CreditCardDto>> Update(Guid id, UpsertCreditCardRequest request, CancellationToken cancellationToken)
    {
        return Ok(await _creditCardService.UpdateAsync(id, request, cancellationToken));
    }
}
