using FamilyFinance.Application.Abstractions;
using FamilyFinance.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FamilyFinance.API.Middleware;

public sealed class WorkspaceResolutionMiddleware
{
    public const string HeaderName = "X-Workspace-Id";
    private readonly RequestDelegate _next;

    public WorkspaceResolutionMiddleware(RequestDelegate next)
    {
        _next = next;
    }

    public async Task InvokeAsync(
        HttpContext context,
        ICurrentUser currentUser,
        IWorkspaceContext workspaceContext,
        FamilyFinanceDbContext db)
    {
        if (currentUser.IsAuthenticated && currentUser.UserId != Guid.Empty)
        {
            var memberships = await db.WorkspaceMembers
                .IgnoreQueryFilters()
                .Where(x => x.UserId == currentUser.UserId)
                .ToListAsync(context.RequestAborted);

            if (memberships.Count > 0)
            {
                Guid? requested = null;
                if (context.Request.Headers.TryGetValue(HeaderName, out var header) &&
                    Guid.TryParse(header.ToString(), out var parsed))
                {
                    requested = parsed;
                }

                var membership = requested is Guid workspaceId
                    ? memberships.FirstOrDefault(x => x.WorkspaceId == workspaceId)
                    : memberships[0];

                if (requested is not null && membership is null)
                {
                    context.Response.StatusCode = StatusCodes.Status403Forbidden;
                    await context.Response.WriteAsJsonAsync(new { message = "Você não pertence a este workspace." });
                    return;
                }

                if (membership is not null)
                {
                    workspaceContext.Set(membership.WorkspaceId, currentUser.UserId, membership.Role);
                }
            }
        }

        await _next(context);
    }
}
