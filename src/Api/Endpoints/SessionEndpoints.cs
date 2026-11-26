using System.Security.Claims;
using App.Api.Security;
using App.Application.Abstractions;
using App.Application.Features.Profile;
using App.Application.Features.Session;
using App.Domain.Accounts;
using Wolverine;

namespace App.Api.Endpoints;

public record CodeRequest(string? Code);

public record TwoFactorRequiredResponse(bool TwoFactorRequired);

public static class SessionEndpoints
{
    public static void MapSession(this IEndpointRouteBuilder app)
    {
        var anonymous = app.MapGroup("/api/auth").AllowAnonymous().RequireRateLimiting(AuthRateLimit.Policy);
        anonymous.MapPost("/login", SignInAsync)
            .WithSummary("Mit Passwort anmelden").Produces(204).Produces<TwoFactorRequiredResponse>(200).ProducesProblem(401).ProducesProblem(403);
        anonymous.MapPost("/login/two-factor",
            (CodeRequest request, IMessageBus bus, ISessionService session, CancellationToken ct) =>
                SecondFactorAsync(request.Code, isRecoveryCode: false, bus, session, ct))
            .WithSummary("Zweiten Faktor mit App-Code bestätigen").Produces(204).ProducesProblem(401);
        anonymous.MapPost("/login/recovery-code",
            (CodeRequest request, IMessageBus bus, ISessionService session, CancellationToken ct) =>
                SecondFactorAsync(request.Code, isRecoveryCode: true, bus, session, ct))
            .WithSummary("Zweiten Faktor mit Wiederherstellungscode bestätigen").Produces(204).ProducesProblem(401);

        app.MapPost("/api/auth/logout", async (ISessionService session) =>
        {
            await session.EndAsync();
            return Results.NoContent();
        })
            .WithSummary("Abmelden").Produces(204);

        app.MapGet("/api/auth/me", async (ClaimsPrincipal user, IMessageBus bus, CancellationToken ct) =>
        {
            var profile = await bus.InvokeAsync<Profile>(new GetProfile(user.AccountId()), ct);
            return Results.Ok(profile);
        })
            .WithSummary("Angemeldetes Konto").Produces<Profile>(200);
    }

    private static async Task<IResult> SignInAsync(
        SignInWithPassword command, IMessageBus bus, ISessionService session, CancellationToken ct)
    {
        var outcome = await bus.InvokeAsync<SignInOutcome>(command, ct);
        return outcome switch
        {
            // Die Sitzung gehört in die Web-Schicht, nicht in den Handler.
            SignInAllowed allowed => await StartAsync(session, allowed.AccountId, SignInMethod.Password),
            SecondFactorRequired required => await AwaitSecondFactorAsync(session, required.AccountId),
            SignInUnconfirmed => Failure(StatusCodes.Status403Forbidden, "account.unconfirmed"),
            SignInDenied => Failure(StatusCodes.Status401Unauthorized, "credentials.invalid"),
        };
    }

    private static async Task<IResult> SecondFactorAsync(
        string? code, bool isRecoveryCode, IMessageBus bus, ISessionService session, CancellationToken ct)
    {
        // Das Konto kommt aus dem Zwischenzustand, nicht aus der Anfrage.
        var accountId = await session.PendingAccountIdAsync();
        if (accountId is null
            || !await bus.InvokeAsync<bool>(new SignInWithSecondFactor(accountId, code, isRecoveryCode), ct))
            return Failure(StatusCodes.Status401Unauthorized, "credentials.invalid");

        await session.EndPendingAsync();
        return await StartAsync(session, accountId, SignInMethod.PasswordAndSecondFactor);
    }

    private static async Task<IResult> StartAsync(ISessionService session, string accountId, SignInMethod method)
    {
        await session.StartAsync(accountId, method);
        return Results.NoContent();
    }

    private static async Task<IResult> AwaitSecondFactorAsync(ISessionService session, string accountId)
    {
        await session.StartPendingSecondFactorAsync(accountId);
        return Results.Ok(new TwoFactorRequiredResponse(true));
    }

    private static IResult Failure(int status, string code) =>
        Results.Problem(statusCode: status, extensions: new Dictionary<string, object?> { ["code"] = code });
}
