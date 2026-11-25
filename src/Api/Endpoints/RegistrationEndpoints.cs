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
        });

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
        });

        // Asynchron, damit die Antwortzeit nicht verrät, ob ein Konto existiert.
        group.MapPost("/resend-confirmation", async (ResendConfirmation command, IMessageBus bus) =>
        {
            await bus.PublishAsync(command);
            return Results.Accepted();
        });
    }

    private static IResult Errors(string code) =>
        Results.ValidationProblem(new Dictionary<string, string[]> { ["errors"] = [code] });
}
