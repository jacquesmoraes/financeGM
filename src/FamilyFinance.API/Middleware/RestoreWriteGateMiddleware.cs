using FamilyFinance.Application.Abstractions;

namespace FamilyFinance.API.Middleware;

public sealed class RestoreWriteGateMiddleware
{
    private readonly RequestDelegate _next;

    public RestoreWriteGateMiddleware(RequestDelegate next)
    {
        _next = next;
    }

    public async Task InvokeAsync(HttpContext context, IRestoreGate restoreGate)
    {
        if (restoreGate.IsActive && !IsSafeRead(context.Request.Method) && !IsAllowedDuringRecovery(context, restoreGate))
        {
            context.Response.StatusCode = StatusCodes.Status409Conflict;
            var message = restoreGate.RequiresManualRecovery
                ? "A instalação aguarda recuperação manual. Novas gravações ficam bloqueadas."
                : "A restauração está em andamento. Novas gravações ficam bloqueadas.";
            await context.Response.WriteAsJsonAsync(new { message });
            return;
        }

        await _next(context);
    }

    private static bool IsSafeRead(string method)
        => HttpMethods.IsGet(method) || HttpMethods.IsHead(method) || HttpMethods.IsOptions(method);

    private static bool IsAllowedDuringRecovery(HttpContext context, IRestoreGate restoreGate)
        => restoreGate.RequiresManualRecovery
            && context.Request.Path.StartsWithSegments("/api/auth");
}
