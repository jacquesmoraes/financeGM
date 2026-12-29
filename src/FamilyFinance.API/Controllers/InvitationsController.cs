using FamilyFinance.API.Auth;
using FamilyFinance.Application.Contracts;
using FamilyFinance.Application.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace FamilyFinance.API.Controllers;

[ApiController]
[Route("api/invitations")]
public sealed class InvitationsController : ControllerBase
{
    private readonly InvitationService _invitationService;
    private readonly IHostEnvironment _environment;

    public InvitationsController(InvitationService invitationService, IHostEnvironment environment)
    {
        _invitationService = invitationService;
        _environment = environment;
    }

    [HttpGet]
    [Authorize]
    public async Task<ActionResult<IReadOnlyList<InvitationDto>>> List(CancellationToken cancellationToken)
    {
        return Ok(await _invitationService.ListAsync(cancellationToken));
    }

    [HttpPost]
    [Authorize]
    public async Task<ActionResult<InvitationDto>> Create(CreateInvitationRequest request, CancellationToken cancellationToken)
    {
        return Ok(await _invitationService.CreateAsync(request, cancellationToken));
    }

    [HttpPost("accept")]
    [AllowAnonymous]
    public async Task<ActionResult<AuthResponse>> Accept(AcceptInvitationRequest request, CancellationToken cancellationToken)
    {
        var (auth, refresh) = await _invitationService.AcceptAsync(request, cancellationToken);
        RefreshCookie.Set(Response, refresh, !_environment.IsDevelopment());
        return Ok(auth);
    }
}
