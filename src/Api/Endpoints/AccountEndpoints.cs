using System.Security.Claims;
using System.Text.Json;
using App.Api.Security;
using App.Application.Abstractions;
using App.Application.Features.Account;
using Wolverine;

namespace App.Api.Endpoints;

public static class AccountEndpoints
{
    public static void MapAccount(this IEndpointRouteBuilder app)
    {
        var account = app.MapGroup("/api/account").RequireRateLimiting(AuthRateLimit.Policy);

        // Frisch, und bei einem Konto mit Passkey oder 2FA zusätzlich stark: Ein gestohlenes Passwort allein
        // soll ein Konto nicht löschen können.
        account.MapPost("/deletion", async (ClaimsPrincipal user, ISessionService session, IMessageBus bus,
            CancellationToken ct) =>
        {
            var status = await bus.InvokeAsync<RequestAccountDeletionStatus>(new RequestAccountDeletion(user.AccountId()), ct);
            if (status == RequestAccountDeletionStatus.LastAdministrator)
                return Results.Problem(statusCode: StatusCodes.Status409Conflict,
                    extensions: new Dictionary<string, object?> { ["code"] = "deletion.last_administrator" });
            await session.EndAsync(); // auch die aktuelle Sitzung, sofort
            return Results.NoContent();
        })
            .AddEndpointFilter<RecentAuthenticationFilter>().AddEndpointFilter<StrongWhenFactorsFilter>()
            .WithSummary("Löschung des Kontos beantragen (14 Tage Bedenkzeit)")
            .Produces(204).ProducesProblem(403).ProducesProblem(409).ProducesProblem(429);

        // Eine Datei zum Speichern, nie zum Zwischenspeichern: Sie enthält personenbezogene Daten.
        account.MapGet("/export", async (ClaimsPrincipal user, HttpContext http, IMessageBus bus, CancellationToken ct) =>
        {
            var document = await bus.InvokeAsync<AccountExportDocument?>(new ExportAccount(user.AccountId()), ct);
            if (document is null) return Results.NotFound();
            http.Response.Headers.CacheControl = "no-store";
            http.Response.Headers.Pragma = "no-cache";
            http.Response.Headers.ContentDisposition = "attachment; filename=\"account-export.json\"";
            return Results.Json(document, JsonSerializerOptions.Web, "application/json");
        })
            .AddEndpointFilter<RecentAuthenticationFilter>().AddEndpointFilter<StrongWhenFactorsFilter>()
            .WithSummary("Eigene gespeicherte Daten als JSON-Datei herunterladen")
            .Produces<AccountExportDocument>(200).ProducesProblem(403).ProducesProblem(404).ProducesProblem(429);

        // Anonym: Der Inhaber ist abgemeldet und kann sich in der Löschfrist nicht anmelden.
        account.MapPost("/deletion/cancel", async (CancelAccountDeletion command, IMessageBus bus, CancellationToken ct) =>
        {
            var status = await bus.InvokeAsync<CancelAccountDeletionStatus>(command, ct);
            return status switch
            {
                CancelAccountDeletionStatus.Cancelled => Results.NoContent(),
                CancelAccountDeletionStatus.InvalidLink => Errors("token.invalid"),
                CancelAccountDeletionStatus.WrongPassword => Errors("password.wrong"),
                _ => throw new InvalidOperationException($"Unbekannter Status {status}."),
            };
        })
            .AllowAnonymous()
            .WithSummary("Löschung mit Link und Passwort widerrufen").Produces(204).ProducesValidationProblem().ProducesProblem(429);
    }

    private static IResult Errors(string code) =>
        Results.ValidationProblem(new Dictionary<string, string[]> { ["errors"] = [code] });
}
