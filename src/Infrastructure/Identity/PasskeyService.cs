using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using App.Application.Abstractions;
using App.Domain.Accounts;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;

namespace App.Infrastructure.Identity;

// Die WebAuthn-Prüfung stammt vollständig aus ASP.NET Core Identity.
// PasskeySignInAsync wird bewusst nicht verwendet: Es blockiert bei automatischer Sperre.
public sealed class PasskeyService(SignInManager<ApplicationUser> signIn, UserManager<ApplicationUser> users,
    AppDbContext database, TimeProvider time) : IPasskeyService
{
    // Deutlich länger als das Zustands-Cookie (5 Minuten) gültig ist.
    private static readonly TimeSpan Retention = TimeSpan.FromHours(1);

    public async Task<string> CreationOptionsAsync(string accountId)
    {
        var user = await RequireAsync(accountId);
        return await signIn.MakePasskeyCreationOptionsAsync(new PasskeyUserEntity
        {
            Id = user.Id,
            Name = user.Email!,
            DisplayName = user.DisplayName ?? user.Email!,
        });
    }

    public async Task<VerifiedPasskey?> VerifyRegistrationAsync(string accountId, string credentialJson)
    {
        PasskeyAttestationResult result;
        try
        {
            result = await signIn.PerformPasskeyAttestationAsync(credentialJson);
        }
        catch (InvalidOperationException)
        {
            return null; // kein passender Vorgang offen
        }

        return result.Succeeded && result.UserEntity.Id == accountId && await ConsumeAsync(credentialJson)
            ? new VerifiedPasskey(result.Passkey)
            : null;
    }

    public async Task AddAsync(string accountId, VerifiedPasskey passkey, PasskeyName name)
    {
        var info = (UserPasskeyInfo)passkey.Handle;
        info.Name = name.Value;
        Ensure(await users.AddOrUpdatePasskeyAsync(await RequireAsync(accountId), info));
    }

    public Task<string> RequestOptionsAsync() => signIn.MakePasskeyRequestOptionsAsync(null);

    public async Task<VerifiedSignIn?> VerifyAssertionAsync(string credentialJson)
    {
        PasskeyAssertionResult<ApplicationUser> result;
        try
        {
            result = await signIn.PerformPasskeyAssertionAsync(credentialJson);
        }
        catch (InvalidOperationException)
        {
            return null; // kein passender Vorgang offen
        }

        if (!result.Succeeded || !await ConsumeAsync(credentialJson)) return null;
        Ensure(await users.AddOrUpdatePasskeyAsync(result.User, result.Passkey)); // Signaturzähler
        // Der Stand, zu dem die geprüften Daten gehören.
        return new(result.User.Id, result.User.SecurityStamp!);
    }

    public async Task<IReadOnlyList<PasskeyInfo>> ListAsync(string accountId) =>
        [.. (await users.GetPasskeysAsync(await RequireAsync(accountId)))
            .OrderBy(p => p.CreatedAt)
            .Select(p => new PasskeyInfo(WebEncoders.Base64UrlEncode(p.CredentialId), p.Name ?? "Passkey", p.CreatedAt))];

    public async Task<bool> RenameAsync(string accountId, string passkeyId, PasskeyName name)
    {
        var user = await RequireAsync(accountId);
        if (!TryDecode(passkeyId, out var id) || await users.GetPasskeyAsync(user, id) is not { } passkey)
            return false;
        passkey.Name = name.Value;
        Ensure(await users.AddOrUpdatePasskeyAsync(user, passkey));
        return true;
    }

    public async Task<bool> RemoveAsync(string accountId, string passkeyId)
    {
        var user = await RequireAsync(accountId);
        // Gesucht wird nur im eigenen Konto: Fremde Passkeys sind nicht unterscheidbar von unbekannten.
        if (!TryDecode(passkeyId, out var id) || await users.GetPasskeyAsync(user, id) is null) return false;
        Ensure(await users.RemovePasskeyAsync(user, id));
        return true;
    }

    // Identity hält den Vorgang nur im Cookie; wer Antwort und Cookie mitschneidet, könnte beides erneut
    // einspielen. Aufruf erst nach erfolgreicher Prüfung: Dann stammt die Challenge sicher vom Server.
    private async Task<bool> ConsumeAsync(string credentialJson)
    {
        if (ReadChallenge(credentialJson) is not { } challenge) return false;
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(challenge)));
        var now = time.GetUtcNow();
        var expired = now - Retention;
        await database.UsedPasskeyChallenges.Where(c => c.UsedAt < expired).ExecuteDeleteAsync();
        return await database.Database.ExecuteSqlAsync(
            $"""INSERT INTO "UsedPasskeyChallenges" ("Hash", "UsedAt") VALUES ({hash}, {now}) ON CONFLICT DO NOTHING""") == 1;
    }

    private static string? ReadChallenge(string credentialJson)
    {
        try
        {
            using var credential = JsonDocument.Parse(credentialJson);
            var clientData = credential.RootElement.GetProperty("response").GetProperty("clientDataJSON").GetString();
            using var data = JsonDocument.Parse(WebEncoders.Base64UrlDecode(clientData!));
            return data.RootElement.GetProperty("challenge").GetString();
        }
        catch (Exception e) when (e is JsonException or FormatException or KeyNotFoundException or InvalidOperationException
                                  or ArgumentNullException)
        {
            return null;
        }
    }

    private static bool TryDecode(string value, out byte[] id)
    {
        try
        {
            id = WebEncoders.Base64UrlDecode(value);
            return true;
        }
        catch (FormatException)
        {
            id = [];
            return false;
        }
    }

    private static void Ensure(IdentityResult result)
    {
        if (!result.Succeeded)
            throw new InvalidOperationException(
                $"Passkey-Änderung fehlgeschlagen: {string.Join(", ", result.Errors.Select(e => e.Code))}");
    }

    private async Task<ApplicationUser> RequireAsync(string accountId) =>
        await users.FindByIdAsync(accountId) ?? throw new InvalidOperationException("Konto nicht gefunden.");
}
