using App.Api.Security;
using App.Application.Abstractions;
using App.Application.Features.Administration;
using App.Application.Features.Recovery;
using Wolverine;

namespace App.Api.Endpoints;

public static class RecoveryEndpoints
{
    public static void MapRecovery(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/auth").AllowAnonymous().RequireRateLimiting(AuthRateLimit.Policy);

        // Asynchron, damit die Antwortzeit nicht verrät, ob ein Konto existiert.
        group.MapPost("/forgot-password", async (RequestPasswordReset command, IMessageBus bus) =>
        {
            await bus.PublishAsync(command);
            return Results.Accepted();
        })
            .WithSummary("Wiederherstellung anfordern").Produces(202);

        group.MapPost("/reset-password", async (ResetPassword command, IMessageBus bus, CancellationToken ct) =>
        {
            var outcome = await bus.InvokeAsync<PasswordResetOutcome>(command, ct);
            if (outcome.Status == PasswordResetStatus.Succeeded)
                await bus.InvokeAsync(new EnsureInitialAdministrator(), ct);
            return outcome.Status switch
            {
                PasswordResetStatus.Succeeded => Results.NoContent(),
                PasswordResetStatus.InvalidLink => Errors(["token.invalid"]),
                PasswordResetStatus.InvalidPassword => Errors([.. outcome.Errors]),
                _ => throw new InvalidOperationException($"Unbekannter Status {outcome.Status}."),
            };
        })
            .WithSummary("Passwort mit Link neu setzen").Produces(204);
    }

    private static IResult Errors(string[] codes) =>
        Results.ValidationProblem(new Dictionary<string, string[]> { ["errors"] = codes });
}
