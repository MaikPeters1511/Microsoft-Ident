using System.Security.Claims;
using App.Api.Security;
using App.Application.Abstractions;
using App.Application.Features.TwoFactor;
using Wolverine;

namespace App.Api.Endpoints;

public static class TwoFactorEndpoints
{
    public static void MapTwoFactor(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/auth/two-factor", async (ClaimsPrincipal user, IMessageBus bus, CancellationToken ct) =>
            Results.Ok(await bus.InvokeAsync<TwoFactorStatus>(new GetTwoFactorStatus(user.AccountId()), ct)));

        // Jede Änderung an 2FA verlangt eine frische Anmeldung.
        var changes = app.MapGroup("/api/auth/two-factor").AddEndpointFilter<RecentAuthenticationFilter>()
            .AddEndpointFilter<AdminFactorProtectionFilter>();

        changes.MapPost("/setup", async (HttpContext http, ISessionService session, IMessageBus bus, CancellationToken ct) =>
        {
            var setup = await bus.InvokeAsync<AuthenticatorSetup?>(new BeginSetup(http.User.AccountId()), ct);
            if (setup is null) return Results.Conflict();
            await session.RefreshAsync(http.User.AccountId()); // neuer Schlüssel ändert den Security Stamp
            return Secret(http, setup);
        });

        changes.MapPost("/enable", async (CodeRequest request, HttpContext http, ISessionService session,
            IMessageBus bus, CancellationToken ct) =>
        {
            var codes = await bus.InvokeAsync<IReadOnlyList<string>?>(
                new EnableTwoFactor(http.User.AccountId(), request.Code), ct);
            if (codes is null)
                return Results.ValidationProblem(new Dictionary<string, string[]> { ["errors"] = ["code.invalid"] });
            await session.RefreshAsync(http.User.AccountId());
            return Secret(http, new { recoveryCodes = codes });
        });

        changes.MapPost("/disable", async (HttpContext http, ISessionService session, IMessageBus bus, CancellationToken ct) =>
        {
            if (!await bus.InvokeAsync<bool>(new DisableTwoFactor(http.User.AccountId()), ct)) return Results.Conflict();
            await session.RefreshAsync(http.User.AccountId());
            return Results.NoContent();
        });

        changes.MapPost("/recovery-codes", async (HttpContext http, IMessageBus bus, CancellationToken ct) =>
        {
            var codes = await bus.InvokeAsync<IReadOnlyList<string>?>(
                new RegenerateRecoveryCodes(http.User.AccountId()), ct);
            return codes is null ? Results.Conflict() : Secret(http, new { recoveryCodes = codes });
        });
    }

    // Schlüssel und Codes dürfen in keinem Cache landen.
    private static IResult Secret<T>(HttpContext http, T value)
    {
        http.Response.Headers.CacheControl = "no-store";
        return Results.Ok(value);
    }
}
