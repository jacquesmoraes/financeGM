using FamilyFinance.API.Auth;
using FamilyFinance.Application.Contracts;
using FamilyFinance.Application.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace FamilyFinance.API.Controllers;

[ApiController]
[Route("api/setup")]
[AllowAnonymous]
public sealed class SetupController : ControllerBase
{
    private readonly SetupService _setupService;
    private readonly IHostEnvironment _environment;

    public SetupController(SetupService setupService, IHostEnvironment environment)
    {
        _setupService = setupService;
        _environment = environment;
    }

    [HttpGet("status")]
    public async Task<ActionResult<SetupStatusResponse>> Status(CancellationToken cancellationToken)
    {
        return Ok(await _setupService.GetStatusAsync(cancellationToken));
    }

    [HttpPost("bootstrap")]
    public async Task<ActionResult<AuthResponse>> Bootstrap(BootstrapRequest request, CancellationToken cancellationToken)
    {
        var (auth, refresh) = await _setupService.BootstrapAsync(request, cancellationToken);
        RefreshCookie.Set(Response, refresh, !_environment.IsDevelopment());
        return Ok(auth);
    }
}
