using System.Security.Claims;
using App.Api.Security;
using App.Application.Abstractions;
using App.Application.Features.TwoFactor;
using Wolverine;

namespace App.Api.Endpoints;

public record RecoveryCodesResponse(IReadOnlyList<string> RecoveryCodes);

public static class TwoFactorEndpoints
{
    public static void MapTwoFactor(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/auth/two-factor", async (ClaimsPrincipal user, IMessageBus bus, CancellationToken ct) =>
            Results.Ok(await bus.InvokeAsync<TwoFactorStatus>(new GetTwoFactorStatus(user.AccountId()), ct)))
            .WithSummary("Status der 2FA").Produces<TwoFactorStatus>(200);

        // Jede Änderung an 2FA verlangt eine frische Anmeldung.
        var changes = app.MapGroup("/api/auth/two-factor").RequireRateLimiting(AuthRateLimit.Policy)
            .AddEndpointFilter<RecentAuthenticationFilter>()
            .AddEndpointFilter<AdminFactorProtectionFilter>();

        changes.MapPost("/setup", async (HttpContext http, ISessionService session, IMessageBus bus, CancellationToken ct) =>
        {
            var setup = await bus.InvokeAsync<AuthenticatorSetup?>(new BeginSetup(http.User.AccountId()), ct);
            if (setup is null) return Results.Conflict();
            await session.RefreshAsync(http.User.AccountId()); // neuer Schlüssel ändert den Security Stamp
            return Secret(http, setup);
        })
            .WithSummary("2FA-Einrichtung beginnen").Produces<AuthenticatorSetup>(200).ProducesProblem(403).ProducesProblem(409).ProducesProblem(429);

        changes.MapPost("/enable", async (CodeRequest request, HttpContext http, ISessionService session,
            IMessageBus bus, CancellationToken ct) =>
        {
            var codes = await bus.InvokeAsync<IReadOnlyList<string>?>(
                new EnableTwoFactor(http.User.AccountId(), request.Code), ct);
            if (codes is null)
                return Results.ValidationProblem(new Dictionary<string, string[]> { ["errors"] = ["code.invalid"] });
            await session.RefreshAsync(http.User.AccountId());
            return Secret(http, new RecoveryCodesResponse(codes));
        })
            .WithSummary("2FA aktivieren").Produces<RecoveryCodesResponse>(200).ProducesProblem(403).ProducesProblem(429);

        changes.MapPost("/disable", async (HttpContext http, ISessionService session, IMessageBus bus, CancellationToken ct) =>
        {
            var status = await bus.InvokeAsync<DisableTwoFactorStatus>(new DisableTwoFactor(http.User.AccountId()), ct);
            switch (status)
            {
                case DisableTwoFactorStatus.Disabled:
                    await session.RefreshAsync(http.User.AccountId());
                    return Results.NoContent();
                case DisableTwoFactorStatus.NotEnabled:
                    return Results.Conflict();
                case DisableTwoFactorStatus.LastFactor:
                    return Results.Problem(statusCode: StatusCodes.Status409Conflict,
                        extensions: new Dictionary<string, object?> { ["code"] = "admin.last_factor" });
                default:
                    throw new InvalidOperationException($"Unbekannter Status {status}.");
            }
        })
            .WithSummary("2FA deaktivieren").Produces(204).ProducesProblem(403).ProducesProblem(409).ProducesProblem(429);

        changes.MapPost("/recovery-codes", async (HttpContext http, IMessageBus bus, CancellationToken ct) =>
        {
            var codes = await bus.InvokeAsync<IReadOnlyList<string>?>(
                new RegenerateRecoveryCodes(http.User.AccountId()), ct);
            return codes is null ? Results.Conflict() : Secret(http, new RecoveryCodesResponse(codes));
        })
            .WithSummary("Neue Wiederherstellungscodes").Produces<RecoveryCodesResponse>(200).ProducesProblem(403).ProducesProblem(409).ProducesProblem(429);
    }

    // Schlüssel und Codes dürfen in keinem Cache landen.
    private static IResult Secret<T>(HttpContext http, T value)
    {
        http.Response.Headers.CacheControl = "no-store";
        return Results.Ok(value);
    }
}
