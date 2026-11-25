using System.Security.Claims;
using App.Application.Abstractions;
using App.Domain.Accounts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Policy;

namespace App.Api.Security;

public static class AdminAccess
{
    public const string Policy = "AdministratorWithStrongSignIn";
    public const string WeakSignIn = "admin.strong_authentication_required";

    public static IServiceCollection AddAdminAccess(this IServiceCollection services)
    {
        services.AddAuthorizationBuilder().AddPolicy(Policy,
            policy => policy.RequireAuthenticatedUser().AddRequirements(new StrongAdministratorRequirement()));
        services.AddScoped<IAuthorizationHandler, StrongAdministratorHandler>();
        services.AddSingleton<IAuthorizationMiddlewareResultHandler, AdminForbiddenResult>();
        return services;
    }
}

public sealed class StrongAdministratorRequirement : IAuthorizationRequirement;

public sealed class StrongAdministratorHandler(IAdministrationStore store, ISessionService session)
    : AuthorizationHandler<StrongAdministratorRequirement>
{
    protected override async Task HandleRequirementAsync(
        AuthorizationHandlerContext context, StrongAdministratorRequirement requirement)
    {
        // Aus der Datenbank statt aus dem Cookie: Entzug und Sperre wirken sofort.
        if (context.User.FindFirstValue(ClaimTypes.NameIdentifier) is not { } accountId
            || !await store.IsActiveAdministratorAsync(accountId))
            return;

        if (await session.CurrentAsync() is { } current && SignInStrength.IsStrong(current.Method))
            context.Succeed(requirement);
        else
            context.Fail(new AuthorizationFailureReason(this, AdminAccess.WeakSignIn));
    }
}

/// <summary>Nur Administratoren erfahren, dass ihnen die starke Anmeldung fehlt.</summary>
public sealed class AdminForbiddenResult : IAuthorizationMiddlewareResultHandler
{
    private readonly AuthorizationMiddlewareResultHandler _default = new();

    public Task HandleAsync(RequestDelegate next, HttpContext context, AuthorizationPolicy policy,
        PolicyAuthorizationResult authorizeResult) =>
        authorizeResult.Forbidden && authorizeResult.AuthorizationFailure?.FailureReasons
            .Any(r => r.Message == AdminAccess.WeakSignIn) == true
            ? Results.Problem(statusCode: StatusCodes.Status403Forbidden,
                extensions: new Dictionary<string, object?> { ["code"] = AdminAccess.WeakSignIn }).ExecuteAsync(context)
            : _default.HandleAsync(next, context, policy, authorizeResult);
}
