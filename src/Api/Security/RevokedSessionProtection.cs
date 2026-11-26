using App.Application.Abstractions;
using Microsoft.AspNetCore.Authorization;

namespace App.Api.Security;

/// <summary>
/// Zwischen zwei Prüfungen des Security Stamps wirkt ein widerrufenes Cookie noch angemeldet. Dürfte es dann
/// etwas ändern, könnte es sich mit einem frischen Cookie selbst erneuern und etwa den Passwort-Reset überstehen.
/// Deshalb wird vor jeder Änderung sofort geprüft. Lesende Anfragen enden mit dem Prüfintervall.
/// </summary>
public static class RevokedSessionProtection
{
    public static IApplicationBuilder UseRevokedSessionProtection(this IApplicationBuilder app) =>
        app.Use(async (context, next) =>
        {
            var method = context.Request.Method;
            var safe = HttpMethods.IsGet(method) || HttpMethods.IsHead(method) || HttpMethods.IsOptions(method);
            // Anonyme Funktionen wie die Anmeldung bleiben auch mit einem alten Cookie nutzbar.
            if (!safe && context.User.Identity?.IsAuthenticated == true
                && context.GetEndpoint()?.Metadata.GetMetadata<IAllowAnonymous>() is null)
            {
                var session = context.RequestServices.GetRequiredService<ISessionService>();
                if (!await session.IsStillValidAsync())
                {
                    await session.EndAsync();
                    context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                    return;
                }
            }
            await next(context);
        });
}
