using FamilyFinance.Application.Contracts;
using FamilyFinance.Application.Services;
using FamilyFinance.Core.Enums;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace FamilyFinance.API.Controllers;

[ApiController]
[Authorize]
[Route("api/accounts")]
public sealed class AccountsController : ControllerBase
{
    private readonly AccountService _accountService;

    public AccountsController(AccountService accountService)
    {
        _accountService = accountService;
    }

    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<AccountDto>>> List(
        [FromQuery] Guid? ownerUserId,
        [FromQuery] AccountOwnership? ownership,
        [FromQuery] Guid? institutionId,
        [FromQuery] AccountKind? kind,
        CancellationToken cancellationToken)
    {
        var filter = new AccountFilter(ownerUserId, ownership, institutionId, kind);
        return Ok(await _accountService.ListAsync(filter, cancellationToken));
    }

    [HttpPost]
    public async Task<ActionResult<AccountDto>> Create(UpsertAccountRequest request, CancellationToken cancellationToken)
    {
        return Ok(await _accountService.CreateAsync(request, cancellationToken));
    }

    [HttpPut("{id:guid}")]
    public async Task<ActionResult<AccountDto>> Update(Guid id, UpsertAccountRequest request, CancellationToken cancellationToken)
    {
        return Ok(await _accountService.UpdateAsync(id, request, cancellationToken));
    }
}
