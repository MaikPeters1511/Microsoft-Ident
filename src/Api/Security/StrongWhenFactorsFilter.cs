using App.Application.Abstractions;
using App.Domain.Accounts;

namespace App.Api.Security;

/// <summary>
/// Daten abrufen und das Konto löschen: Hat das Konto einen Passkey oder 2FA, genügt das Passwort allein nicht.
/// Ein Konto nur mit Passwort kann nie stark angemeldet sein; für dieses gilt allein die frische Anmeldung
/// (<see cref="RecentAuthenticationFilter"/>).
/// </summary>
public sealed class StrongWhenFactorsFilter(ISessionService session, IAdministrationStore store) : IEndpointFilter
{
    public const string Code = "auth.strong_sign_in_required";

    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        if (await session.CurrentAsync() is { } current && SignInStrength.IsStrong(current.Method))
            return await next(context);

        var account = await store.FindAsync(context.HttpContext.User.AccountId());
        return account is not null && FactorProtection.RequiresStrongSignInForSensitiveData(
            account.PasskeyCount > 0, account.TwoFactorEnabled)
            ? Results.Problem(statusCode: StatusCodes.Status403Forbidden,
                extensions: new Dictionary<string, object?> { ["code"] = Code })
            : await next(context);
    }
}
