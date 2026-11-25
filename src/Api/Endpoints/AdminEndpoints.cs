using System.Security.Claims;
using App.Api.Security;
using App.Application.Abstractions;
using App.Application.Features.Administration;
using App.Domain.Accounts;
using Wolverine;

namespace App.Api.Endpoints;

public record AccountSearchRequest(string? Search, int? Page);

public static class AdminEndpoints
{
    public static void MapAdmin(this IEndpointRouteBuilder app)
    {
        var users = app.MapGroup("/api/admin/users").RequireAuthorization(AdminAccess.Policy);

        // POST, damit Suchbegriffe (E-Mail-Teile) nicht in Request-Logs landen.
        users.MapPost("/search", async (AccountSearchRequest request, IMessageBus bus, CancellationToken ct) =>
            Results.Ok(await bus.InvokeAsync<AccountPage>(new SearchAccounts(request.Search, request.Page), ct)));

        users.MapGet("/{id}", async (string id, IMessageBus bus, CancellationToken ct) =>
            await bus.InvokeAsync<AccountDetails?>(new GetAccountDetails(id), ct) is { } details
                ? Results.Ok(details)
                : Results.NotFound());

        users.MapPost("/{id}/resend-confirmation",
            (string id, ClaimsPrincipal user, IMessageBus bus, CancellationToken ct) =>
                ChangeAsync(user, id, AdminAction.ResendConfirmation, bus, ct));

        var sensitive = users.MapGroup("").AddEndpointFilter<RecentAuthenticationFilter>();
        sensitive.MapPut("/{id}/administrator", (string id, ClaimsPrincipal user, IMessageBus bus, CancellationToken ct) =>
            ChangeAsync(user, id, AdminAction.GrantAdministrator, bus, ct));
        sensitive.MapDelete("/{id}/administrator", (string id, ClaimsPrincipal user, IMessageBus bus, CancellationToken ct) =>
            ChangeAsync(user, id, AdminAction.RevokeAdministrator, bus, ct));
        sensitive.MapPost("/{id}/block", (string id, ClaimsPrincipal user, IMessageBus bus, CancellationToken ct) =>
            ChangeAsync(user, id, AdminAction.Block, bus, ct));
        sensitive.MapPost("/{id}/unblock", (string id, ClaimsPrincipal user, IMessageBus bus, CancellationToken ct) =>
            ChangeAsync(user, id, AdminAction.Unblock, bus, ct));
        sensitive.MapPost("/{id}/reset-two-factor", (string id, ClaimsPrincipal user, IMessageBus bus, CancellationToken ct) =>
            ChangeAsync(user, id, AdminAction.ResetTwoFactor, bus, ct));
    }

    private static async Task<IResult> ChangeAsync(
        ClaimsPrincipal user, string targetId, AdminAction action, IMessageBus bus, CancellationToken ct)
    {
        var status = await bus.InvokeAsync<ChangeAccountStatus>(new ChangeAccount(user.AccountId(), targetId, action), ct);
        return status switch
        {
            ChangeAccountStatus.Done => Results.NoContent(),
            ChangeAccountStatus.NotFound => Results.NotFound(),
            ChangeAccountStatus.NotAdministrator => Results.StatusCode(StatusCodes.Status403Forbidden),
            ChangeAccountStatus.Self => Conflict("admin.self"),
            ChangeAccountStatus.Unconfirmed => Conflict("admin.unconfirmed"),
            ChangeAccountStatus.NotApplicable => Conflict("admin.not_applicable"),
            _ => throw new InvalidOperationException($"Unbekannter Status {status}."),
        };
    }

    private static IResult Conflict(string code) => Results.Problem(
        statusCode: StatusCodes.Status409Conflict, extensions: new Dictionary<string, object?> { ["code"] = code });
}
