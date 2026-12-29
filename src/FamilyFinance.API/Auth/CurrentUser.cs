using System.Security.Claims;
using FamilyFinance.Application.Abstractions;
using FamilyFinance.Core.Enums;

namespace FamilyFinance.API.Auth;

public sealed class CurrentUser : ICurrentUser
{
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly IWorkspaceContext _workspaceContext;

    public CurrentUser(IHttpContextAccessor httpContextAccessor, IWorkspaceContext workspaceContext)
    {
        _httpContextAccessor = httpContextAccessor;
        _workspaceContext = workspaceContext;
    }

    public bool IsAuthenticated =>
        _httpContextAccessor.HttpContext?.User.Identity?.IsAuthenticated == true;

    public Guid UserId
    {
        get
        {
            var value = _httpContextAccessor.HttpContext?.User.FindFirstValue(ClaimTypes.NameIdentifier)
                ?? _httpContextAccessor.HttpContext?.User.FindFirstValue("sub");
            return Guid.TryParse(value, out var id) ? id : Guid.Empty;
        }
    }

    public string Email =>
        _httpContextAccessor.HttpContext?.User.FindFirstValue(ClaimTypes.Email)
        ?? _httpContextAccessor.HttpContext?.User.FindFirstValue("email")
        ?? string.Empty;

    public Guid? WorkspaceId => _workspaceContext.WorkspaceId;
    public WorkspaceRole? Role => _workspaceContext.Role;
}
