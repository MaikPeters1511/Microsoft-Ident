using System.Globalization;
using System.Security.Claims;
using App.Application.Abstractions;
using App.Domain.Accounts;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace App.Infrastructure.Identity;

public sealed class SessionService(SignInManager<ApplicationUser> signIn, UserManager<ApplicationUser> users,
    IHttpContextAccessor accessor, TimeProvider time, AppDbContext database) : ISessionService
{
    // Eigenschaften statt Claims: Claims gehen bei der Prüfung des Security Stamps verloren.
    private const string MethodKey = "app.method";
    private const string TimeKey = "app.authenticatedAt";
    private const string AccountClaim = "sub";
    private const string StampClaim = "stamp";

    private HttpContext Http => accessor.HttpContext ?? throw new InvalidOperationException("Kein HTTP-Kontext.");

    public async Task<bool> StartAsync(string accountId, SignInMethod method, string stamp)
    {
        var user = await RequireAsync(accountId);
        // Nur ein schon verfolgtes Konto kann veraltet sein; sonst kam es gerade frisch aus dem Speicher.
        if (database.Entry(user).State != EntityState.Detached) await database.Entry(user).ReloadAsync();
        // Das Cookie entsteht aus genau diesem Stand. Eine spätere Änderung beendet es.
        // Auch ein Passkey oder zweiter Faktor führt hierher: In der Löschfrist beginnt keine Sitzung.
        if (user.SecurityStamp != stamp || user.BlockedAt is not null || user.DeletionDueAt is not null) return false;
        var properties = new AuthenticationProperties { IsPersistent = false };
        properties.Items[MethodKey] = method.ToString();
        properties.Items[TimeKey] = time.GetUtcNow().ToString("O", CultureInfo.InvariantCulture);
        await signIn.SignInWithClaimsAsync(user, properties, []);
        return true;
    }

    public async Task RefreshAsync(string accountId)
    {
        var user = await RequireAsync(accountId);
        // Hat diese Anfrage selbst den Security Stamp geprüft, ist das Konto hier bereits geladen,
        // und zwar mit dem Stand vor der Änderung. Ohne Neuladen entstünde ein sofort ungültiges Cookie.
        await database.Entry(user).ReloadAsync();
        await signIn.RefreshSignInAsync(user);
    }

    public async Task<SessionInfo?> CurrentAsync()
    {
        var items = (await Http.AuthenticateAsync(IdentityConstants.ApplicationScheme)).Properties?.Items;
        return items is not null
            && items.TryGetValue(MethodKey, out var method) && Enum.TryParse<SignInMethod>(method, out var parsed)
            && items.TryGetValue(TimeKey, out var at)
            && DateTimeOffset.TryParse(at, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var when)
                ? new SessionInfo(parsed, when)
                : null;
    }

    // Prüft Security Stamp und, über AccountSignInManager, die administrative Sperre.
    public async Task<bool> IsStillValidAsync() => await signIn.ValidateSecurityStampAsync(Http.User) is not null;

    public Task EndAsync() => signIn.SignOutAsync();

    public async Task StartPendingSecondFactorAsync(string accountId, string stamp)
    {
        var user = await RequireAsync(accountId);
        var identity = new ClaimsIdentity(
            [new Claim(AccountClaim, user.Id), new Claim(StampClaim, stamp)],
            IdentityConstants.TwoFactorUserIdScheme);
        await Http.SignInAsync(IdentityConstants.TwoFactorUserIdScheme, new ClaimsPrincipal(identity));
    }

    public async Task<PendingSignIn?> PendingAsync()
    {
        var principal = (await Http.AuthenticateAsync(IdentityConstants.TwoFactorUserIdScheme)).Principal;
        var id = principal?.FindFirstValue(AccountClaim);
        if (id is null || await users.FindByIdAsync(id) is not { } user) return null;
        var stamp = principal!.FindFirstValue(StampClaim);
        return stamp is not null && stamp == await users.GetSecurityStampAsync(user) ? new(id, stamp) : null;
    }

    public Task EndPendingAsync() => Http.SignOutAsync(IdentityConstants.TwoFactorUserIdScheme);

    private async Task<ApplicationUser> RequireAsync(string accountId) =>
        await users.FindByIdAsync(accountId) ?? throw new InvalidOperationException("Konto nicht gefunden.");
}
