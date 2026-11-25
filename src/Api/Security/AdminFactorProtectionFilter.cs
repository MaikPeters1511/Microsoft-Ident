using App.Application.Abstractions;
using App.Domain.Accounts;

namespace App.Api.Security;

public sealed class AdminFactorProtectionFilter(ISessionService session, IAdministrationStore store)
    : IEndpointFilter
{
    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        if (await session.CurrentAsync() is { } current && SignInStrength.IsStrong(current.Method))
            return await next(context);

        var account = await store.FindAsync(context.HttpContext.User.AccountId());
        return account is not null && FactorProtection.RequiresStrongSignIn(
            account.Roles.Contains(AccountRoles.Administrator), account.PasskeyCount > 0, account.TwoFactorEnabled)
            ? Results.Problem(statusCode: StatusCodes.Status403Forbidden,
                extensions: new Dictionary<string, object?> { ["code"] = AdminAccess.WeakSignIn })
            : await next(context);
    }
}
