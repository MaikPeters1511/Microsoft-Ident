using App.Api.Security;
using App.Application.Features.Administration;
using App.Application.Features.Registration;
using Wolverine;

namespace App.Api.Endpoints;

public static class RegistrationEndpoints
{
    public static void MapRegistration(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/auth").AllowAnonymous().RequireRateLimiting(AuthRateLimit.Policy);

        group.MapPost("/register", async (RegisterAccount command, IMessageBus bus, CancellationToken ct) =>
        {
            var result = await bus.InvokeAsync<RegisterAccountResult>(command, ct);
            return result switch
            {
                RegistrationAccepted => Results.Accepted(),
                RegistrationRejected rejected => Results.ValidationProblem(
                    new Dictionary<string, string[]> { ["errors"] = [.. rejected.Errors] }),
            };
        })
            .WithSummary("Konto anlegen; die Antwort verrät nicht, ob die Adresse vergeben ist").Produces(202).ProducesValidationProblem();

        group.MapPost("/confirm-email", async (ConfirmEmail command, IMessageBus bus, CancellationToken ct) =>
        {
            var status = await bus.InvokeAsync<ConfirmEmailStatus>(command, ct);
            if (status == ConfirmEmailStatus.Confirmed)
                await bus.InvokeAsync(new EnsureInitialAdministrator(), ct);
            return status switch
            {
                ConfirmEmailStatus.Confirmed => Results.NoContent(),
                ConfirmEmailStatus.InvalidLink => Errors("token.invalid"),
                ConfirmEmailStatus.WrongPassword => Errors("password.wrong"),
                _ => throw new InvalidOperationException($"Unbekannter Status {status}."),
            };
        })
            .WithSummary("Adresse mit Link und Passwort bestätigen").Produces(204);

        // Asynchron, damit die Antwortzeit nicht verrät, ob ein Konto existiert.
        group.MapPost("/resend-confirmation", async (ResendConfirmation command, IMessageBus bus) =>
        {
            await bus.PublishAsync(command);
            return Results.Accepted();
        })
            .WithSummary("Bestätigung erneut anfordern").Produces(202);
    }

    private static IResult Errors(string code) =>
        Results.ValidationProblem(new Dictionary<string, string[]> { ["errors"] = [code] });
}
