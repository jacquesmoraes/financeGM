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
        if (restoreGate.IsActive && !IsSafeRead(context.Request.Method))
        {
            context.Response.StatusCode = StatusCodes.Status409Conflict;
            await context.Response.WriteAsJsonAsync(new { message = "A restauração está em andamento. Novas gravações ficam bloqueadas." });
            return;
        }

        await _next(context);
    }

    private static bool IsSafeRead(string method)
        => HttpMethods.IsGet(method) || HttpMethods.IsHead(method) || HttpMethods.IsOptions(method);
}
