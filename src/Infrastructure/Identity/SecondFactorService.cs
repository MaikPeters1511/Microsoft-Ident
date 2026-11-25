using System.Security.Cryptography;
using System.Text;
using App.Application.Abstractions;
using Microsoft.AspNetCore.Identity;

namespace App.Infrastructure.Identity;

public sealed class SecondFactorService(UserManager<ApplicationUser> users, TimeProvider time) : ISecondFactorService
{
    private const int RecoveryCodeCount = 10;

    // Länger als das Zeitfenster, in dem Identity einen App-Code akzeptiert.
    private static readonly TimeSpan ReplayWindow = TimeSpan.FromMinutes(10);

    public async Task<TwoFactorStatus> StatusAsync(string accountId)
    {
        var user = await RequireAsync(accountId);
        return new(user.TwoFactorEnabled, await users.CountRecoveryCodesAsync(user));
    }

    public async Task<AuthenticatorSetup> BeginSetupAsync(string accountId)
    {
        var user = await RequireAsync(accountId);
        Ensure(await users.ResetAuthenticatorKeyAsync(user));
        var key = await users.GetAuthenticatorKeyAsync(user)
            ?? throw new InvalidOperationException("Kein Schlüssel erzeugt.");
        return new(key, $"otpauth://totp/App:{Uri.EscapeDataString(user.Email!)}?secret={key}&issuer=App&digits=6");
    }

    public async Task<bool> VerifyAuthenticatorCodeAsync(string accountId, string code)
    {
        var user = await RequireAsync(accountId);
        var normalized = code.Replace(" ", "").Replace("-", "");
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(normalized)));
        var now = time.GetUtcNow();

        // Identity akzeptiert denselben Code mehrfach; ein mitgelesener Code darf nicht noch einmal wirken.
        if (user.LastAuthenticatorCodeHash == hash && now - user.LastAuthenticatorCodeAt < ReplayWindow)
            return false;
        if (!await users.VerifyTwoFactorTokenAsync(user, users.Options.Tokens.AuthenticatorTokenProvider, normalized))
            return false;

        user.LastAuthenticatorCodeHash = hash;
        user.LastAuthenticatorCodeAt = now;
        Ensure(await users.UpdateAsync(user));
        return true;
    }

    public async Task<bool> RedeemRecoveryCodeAsync(string accountId, string code) =>
        (await users.RedeemTwoFactorRecoveryCodeAsync(await RequireAsync(accountId), code.Trim())).Succeeded;

    public async Task<IReadOnlyList<string>> EnableAsync(string accountId)
    {
        var user = await RequireAsync(accountId);
        Ensure(await users.SetTwoFactorEnabledAsync(user, true));
        return await NewCodesAsync(user, RecoveryCodeCount);
    }

    public async Task DisableAsync(string accountId)
    {
        var user = await RequireAsync(accountId);
        Ensure(await users.SetTwoFactorEnabledAsync(user, false));
        Ensure(await users.ResetAuthenticatorKeyAsync(user));
        await NewCodesAsync(user, 0);
    }

    public async Task<IReadOnlyList<string>> RegenerateRecoveryCodesAsync(string accountId) =>
        await NewCodesAsync(await RequireAsync(accountId), RecoveryCodeCount);

    private async Task<IReadOnlyList<string>> NewCodesAsync(ApplicationUser user, int count) =>
        [.. await users.GenerateNewTwoFactorRecoveryCodesAsync(user, count)
            ?? throw new InvalidOperationException("Wiederherstellungscodes konnten nicht erzeugt werden.")];

    private static void Ensure(IdentityResult result)
    {
        if (!result.Succeeded)
            throw new InvalidOperationException(
                $"2FA-Änderung fehlgeschlagen: {string.Join(", ", result.Errors.Select(e => e.Code))}");
    }

    private async Task<ApplicationUser> RequireAsync(string accountId) =>
        await users.FindByIdAsync(accountId) ?? throw new InvalidOperationException("Konto nicht gefunden.");
}
