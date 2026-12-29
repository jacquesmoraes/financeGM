using FamilyFinance.API.Auth;
using FamilyFinance.Application.Abstractions;
using FamilyFinance.Application.Contracts;
using FamilyFinance.Application.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace FamilyFinance.API.Controllers;

[ApiController]
[Route("api/auth")]
public sealed class AuthController : ControllerBase
{
    private readonly AuthService _authService;
    private readonly ICurrentUser _currentUser;
    private readonly IHostEnvironment _environment;

    public AuthController(AuthService authService, ICurrentUser currentUser, IHostEnvironment environment)
    {
        _authService = authService;
        _currentUser = currentUser;
        _environment = environment;
    }

    [HttpPost("login")]
    [AllowAnonymous]
    public async Task<ActionResult<AuthResponse>> Login(LoginRequest request, CancellationToken cancellationToken)
    {
        var (auth, refresh) = await _authService.LoginAsync(request, cancellationToken);
        RefreshCookie.Set(Response, refresh, !_environment.IsDevelopment());
        return Ok(auth);
    }

    [HttpPost("refresh")]
    [AllowAnonymous]
    public async Task<ActionResult<AuthResponse>> Refresh(CancellationToken cancellationToken)
    {
        Request.Cookies.TryGetValue(RefreshCookie.Name, out var refreshToken);
        var (auth, refresh) = await _authService.RefreshAsync(refreshToken ?? string.Empty, cancellationToken);
        RefreshCookie.Set(Response, refresh, !_environment.IsDevelopment());
        return Ok(auth);
    }

    [HttpPost("logout")]
    [AllowAnonymous]
    public async Task<IActionResult> Logout(CancellationToken cancellationToken)
    {
        Request.Cookies.TryGetValue(RefreshCookie.Name, out var refreshToken);
        await _authService.LogoutAsync(refreshToken, cancellationToken);
        RefreshCookie.Clear(Response, !_environment.IsDevelopment());
        return NoContent();
    }

    [HttpGet("me")]
    [Authorize]
    public async Task<ActionResult<AuthResponse>> Me(CancellationToken cancellationToken)
    {
        return Ok(await _authService.GetCurrentAsync(_currentUser.UserId, cancellationToken));
    }
}
