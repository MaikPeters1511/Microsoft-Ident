using System.Security.Claims;
using App.Api.Security;
using App.Application.Abstractions;
using App.Application.Features.Session;
using App.Domain.Accounts;
using Wolverine;

namespace App.Api.Endpoints;

public static class SessionEndpoints
{
    public static void MapSession(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/auth/login", SignInAsync).AllowAnonymous().RequireRateLimiting(AuthRateLimit.Policy);

        app.MapPost("/api/auth/logout", async (ISessionService session) =>
        {
            await session.EndAsync();
            return Results.NoContent();
        });

        app.MapGet("/api/auth/me", (ClaimsPrincipal user) => Results.Ok(new { email = user.Identity!.Name }));
    }

    private static async Task<IResult> SignInAsync(
        SignInWithPassword command, IMessageBus bus, ISessionService session, CancellationToken ct)
    {
        var outcome = await bus.InvokeAsync<SignInOutcome>(command, ct);
        return outcome switch
        {
            // Die Sitzung gehört in die Web-Schicht, nicht in den Handler.
            SignInAllowed allowed => await StartAsync(session, allowed.AccountId),
            SignInUnconfirmed => Failure(StatusCodes.Status403Forbidden, "account.unconfirmed"),
            SignInDenied => Failure(StatusCodes.Status401Unauthorized, "credentials.invalid"),
            SecondFactorRequired => Failure(StatusCodes.Status401Unauthorized, "credentials.invalid"),
        };
    }

    private static async Task<IResult> StartAsync(ISessionService session, string accountId)
    {
        await session.StartAsync(accountId, SignInMethod.Password);
        return Results.NoContent();
    }

    private static IResult Failure(int status, string code) =>
        Results.Problem(statusCode: status, extensions: new Dictionary<string, object?> { ["code"] = code });
}
