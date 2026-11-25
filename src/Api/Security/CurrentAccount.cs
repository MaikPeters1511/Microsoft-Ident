using System.Security.Claims;

namespace App.Api.Security;

public static class CurrentAccount
{
    /// <summary>Die Konto-ID kommt immer aus der Sitzung, nie aus der Anfrage.</summary>
    public static string AccountId(this ClaimsPrincipal user) =>
        user.FindFirstValue(ClaimTypes.NameIdentifier)
        ?? throw new InvalidOperationException("Sitzung ohne Konto-ID.");
}
