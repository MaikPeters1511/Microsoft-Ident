using System.Security.Claims;
using App.Api.Security;
using App.Application.Abstractions;
using App.Application.Features.Passkeys;
using App.Domain.Accounts;
using Wolverine;

namespace App.Api.Endpoints;

public record CredentialRequest(string? CredentialJson);

public record PasskeyNameRequest(string? Name);

public static class PasskeyEndpoints
{
    public static void MapPasskeys(this IEndpointRouteBuilder app)
    {
        var anonymous = app.MapGroup("/api/auth/passkeys").AllowAnonymous().RequireRateLimiting(AuthRateLimit.Policy);

        anonymous.MapPost("/request-options", async (IMessageBus bus, CancellationToken ct) =>
            Options(await bus.InvokeAsync<string>(new CreatePasskeyRequestOptions(), ct)))
            .WithSummary("WebAuthn-Optionen zur Anmeldung").Produces<System.Text.Json.JsonElement>(200);

        anonymous.MapPost("/sign-in", async (CredentialRequest request, ISessionService session,
            IMessageBus bus, CancellationToken ct) =>
        {
            if (await bus.InvokeAsync<VerifiedSignIn?>(new SignInWithPasskey(request.CredentialJson), ct)
                is not { } verified)
                return Failure(StatusCodes.Status401Unauthorized, "credentials.invalid");

            await session.EndPendingAsync();
            // Starke Anmeldung: Gerätebesitz und Benutzerverifikation. Kein zusätzlicher Code.
            return await session.StartAsync(verified.AccountId, SignInMethod.Passkey, verified.Stamp)
                ? Results.NoContent()
                : Failure(StatusCodes.Status401Unauthorized, "credentials.invalid");
        })
            .WithSummary("Mit Passkey anmelden").Produces(204).ProducesProblem(401);

        app.MapGet("/api/auth/passkeys", async (ClaimsPrincipal user, IMessageBus bus, CancellationToken ct) =>
            Results.Ok(await bus.InvokeAsync<IReadOnlyList<PasskeyInfo>>(new ListPasskeys(user.AccountId()), ct)))
            .WithSummary("Eigene Passkeys auflisten").Produces<IReadOnlyList<PasskeyInfo>>(200);

        app.MapPut("/api/auth/passkeys/{id}", async (string id, PasskeyNameRequest request, ClaimsPrincipal user,
            IMessageBus bus, CancellationToken ct) =>
        {
            var status = await bus.InvokeAsync<RenameStatus>(new RenamePasskey(user.AccountId(), id, request.Name), ct);
            return status switch
            {
                RenameStatus.Renamed => Results.NoContent(),
                RenameStatus.InvalidName => Errors("passkeyName.invalid"),
                RenameStatus.NotFound => Results.NotFound(),
                _ => throw new InvalidOperationException($"Unbekannter Status {status}."),
            };
        })
            .WithSummary("Passkey umbenennen").Produces(204).ProducesProblem(404);

        // Neue und entfernte Zugangswege verlangen eine frische Anmeldung.
        var changes = app.MapGroup("/api/auth/passkeys").AddEndpointFilter<RecentAuthenticationFilter>()
            .AddEndpointFilter<AdminFactorProtectionFilter>();

        changes.MapPost("/creation-options", async (HttpContext http, IMessageBus bus, CancellationToken ct) =>
            await bus.InvokeAsync<string?>(new CreatePasskeyOptions(http.User.AccountId()), ct) is { } json
                ? Options(json)
                : Failure(StatusCodes.Status409Conflict, "passkey.limit"))
            .WithSummary("WebAuthn-Optionen zur Registrierung").Produces<System.Text.Json.JsonElement>(200).ProducesProblem(403).ProducesProblem(409);

        changes.MapPost("/register", async (CredentialRequest request, ClaimsPrincipal user,
            IMessageBus bus, CancellationToken ct) =>
        {
            var status = await bus.InvokeAsync<RegisterPasskeyStatus>(
                new RegisterPasskey(user.AccountId(), request.CredentialJson), ct);
            return status switch
            {
                RegisterPasskeyStatus.Added => Results.NoContent(),
                RegisterPasskeyStatus.Invalid => Errors("passkey.invalid"),
                RegisterPasskeyStatus.LimitReached => Failure(StatusCodes.Status409Conflict, "passkey.limit"),
                _ => throw new InvalidOperationException($"Unbekannter Status {status}."),
            };
        })
            .WithSummary("Passkey speichern").Produces(204).ProducesProblem(403).ProducesProblem(409);

        changes.MapDelete("/{id}", async (string id, ClaimsPrincipal user, IMessageBus bus, CancellationToken ct) =>
        {
            var status = await bus.InvokeAsync<RemovePasskeyStatus>(new RemovePasskey(user.AccountId(), id), ct);
            return status switch
            {
                RemovePasskeyStatus.Removed => Results.NoContent(),
                RemovePasskeyStatus.NotFound => Results.NotFound(),
                RemovePasskeyStatus.LastFactor => Failure(StatusCodes.Status409Conflict, "admin.last_factor"),
                _ => throw new InvalidOperationException($"Unbekannter Status {status}."),
            };
        })
            .WithSummary("Passkey löschen").Produces(204).ProducesProblem(403).ProducesProblem(404).ProducesProblem(409);
    }

    private static IResult Options(string json) => Results.Content(json, "application/json");

    private static IResult Failure(int status, string code) =>
        Results.Problem(statusCode: status, extensions: new Dictionary<string, object?> { ["code"] = code });

    private static IResult Errors(string code) =>
        Results.ValidationProblem(new Dictionary<string, string[]> { ["errors"] = [code] });
}
