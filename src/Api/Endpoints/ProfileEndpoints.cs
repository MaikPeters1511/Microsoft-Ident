using System.Security.Claims;
using App.Api.Security;
using App.Application.Abstractions;
using App.Application.Features.Profile;
using Wolverine;

namespace App.Api.Endpoints;

public record DisplayNameRequest(string? DisplayName);

public record PreferencesRequest(string? Language, string? Theme, string? ColorTheme);

public record ChangePasswordRequest(string? CurrentPassword, string? NewPassword);

public static class ProfileEndpoints
{
    public static void MapProfile(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/profile", async (ClaimsPrincipal user, IMessageBus bus, CancellationToken ct) =>
            Results.Ok(await bus.InvokeAsync<Profile>(new GetProfile(user.AccountId()), ct)))
            .WithSummary("Eigenes Profil lesen").Produces<Profile>(200);

        app.MapPut("/api/profile/display-name",
            async (DisplayNameRequest request, ClaimsPrincipal user, IMessageBus bus, CancellationToken ct) =>
                await bus.InvokeAsync<bool>(new UpdateDisplayName(user.AccountId(), request.DisplayName), ct)
                    ? Results.NoContent()
                    : Errors(["displayName.invalid"]))
            .WithSummary("Anzeigenamen ändern").Produces(204);

        app.MapPut("/api/profile/preferences",
            async (PreferencesRequest request, ClaimsPrincipal user, IMessageBus bus, CancellationToken ct) =>
                await bus.InvokeAsync<bool>(new UpdatePreferences(user.AccountId(), request.Language, request.Theme, request.ColorTheme), ct)
                    ? Results.NoContent()
                    : Errors(["preferences.invalid"]))
            .WithSummary("Sprache und Theme speichern").Produces(204);

        app.MapPost("/api/auth/change-password", async (ChangePasswordRequest request, ClaimsPrincipal user,
            ISessionService session, IMessageBus bus, CancellationToken ct) =>
        {
            var outcome = await bus.InvokeAsync<ChangePasswordOutcome>(
                new ChangePassword(user.AccountId(), request.CurrentPassword, request.NewPassword), ct);
            switch (outcome.Status)
            {
                case ChangePasswordStatus.Changed:
                    await session.RefreshAsync(user.AccountId()); // andere Sitzungen enden, die eigene bleibt
                    return Results.NoContent();
                case ChangePasswordStatus.WrongPassword:
                    return Errors(["password.wrong"]);
                case ChangePasswordStatus.InvalidPassword:
                    return Errors([.. outcome.Errors]);
                default:
                    throw new InvalidOperationException($"Unbekannter Status {outcome.Status}.");
            }
        }).RequireRateLimiting(AuthRateLimit.Policy)
            .WithSummary("Eigenes Passwort ändern").Produces(204);
    }

    private static IResult Errors(string[] codes) =>
        Results.ValidationProblem(new Dictionary<string, string[]> { ["errors"] = codes });
}
