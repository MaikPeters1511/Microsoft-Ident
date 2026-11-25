using App.Application.Abstractions;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace App.Infrastructure.Identity;

// Bewusst ohne SignInManager.CheckPasswordSignInAsync: Der verrät unbestätigte Konten auch bei
// falschem Passwort und zählt dann keinen Fehlversuch.
public sealed class CredentialService(UserManager<ApplicationUser> users, AppDbContext database) : ICredentialService
{
    // Zeilensperre in PostgreSQL: gilt über alle Anfragen und API-Instanzen hinweg.
    public async Task<T> ExclusiveAsync<T>(AccountRef account, Func<Task<T>> action)
    {
        await using var transaction = await database.Database.BeginTransactionAsync();
        await database.Database.ExecuteSqlAsync(
            $"""SELECT 1 FROM "AspNetUsers" WHERE "Id" = {account.Id} FOR UPDATE""");
        // Ein vor der Sperre geladenes Konto ist veraltet.
        await database.Entry(await RequireAsync(account.Id)).ReloadAsync();
        var result = await action();
        await transaction.CommitAsync();
        return result;
    }

    public async Task<bool> IsLockedAsync(AccountRef account) =>
        await users.IsLockedOutAsync(await RequireAsync(account.Id));

    public async Task<bool> CheckPasswordAsync(AccountRef account, string password) =>
        await users.CheckPasswordAsync(await RequireAsync(account.Id), password);

    /// <remarks>Nur innerhalb von <see cref="ExclusiveAsync{T}"/> aufrufen.</remarks>
    public async Task<bool> RegisterFailureAsync(AccountRef account)
    {
        var user = await RequireAsync(account.Id);
        var result = await users.AccessFailedAsync(user);
        if (!result.Succeeded)
            throw new InvalidOperationException(
                $"Fehlversuch konnte nicht gezählt werden: {string.Join(", ", result.Errors.Select(e => e.Code))}");
        return await users.IsLockedOutAsync(user);
    }

    public async Task ResetFailuresAsync(AccountRef account) =>
        await users.ResetAccessFailedCountAsync(await RequireAsync(account.Id));

    public async Task<string> CreatePasswordResetTokenAsync(AccountRef account) =>
        UrlToken.Encode(await users.GeneratePasswordResetTokenAsync(await RequireAsync(account.Id)));

    public async Task<PasswordResetOutcome> ResetPasswordAsync(string accountId, string token, string newPassword)
    {
        var invalidLink = new PasswordResetOutcome(PasswordResetStatus.InvalidLink, null, []);
        var user = await users.FindByIdAsync(accountId);
        if (user is null || !UrlToken.TryDecode(token, out var decoded))
            return invalidLink;

        // Erst das Token prüfen: Ohne gültigen Link gibt es keine Auskunft über Passwortregeln.
        if (!await users.VerifyUserTokenAsync(user, PasswordResetTokenProvider.Name,
                UserManager<ApplicationUser>.ResetPasswordTokenPurpose, decoded))
            return invalidLink;

        var errors = await PasswordRules.ValidateAsync(users, newPassword);
        if (errors.Count > 0) return new(PasswordResetStatus.InvalidPassword, null, errors);

        // Ändert den Security Stamp: Link verbraucht, bestehende Sitzungen enden.
        if (!(await users.ResetPasswordAsync(user, decoded, newPassword)).Succeeded) return invalidLink;

        // Der Link belegt den Zugriff auf das Postfach und bestätigt damit die Adresse.
        if (!user.EmailConfirmed)
        {
            user.EmailConfirmed = true;
            var confirmed = await users.UpdateAsync(user);
            if (!confirmed.Succeeded)
                throw new InvalidOperationException("Adresse konnte nicht bestätigt werden.");
        }

        await users.SetLockoutEndDateAsync(user, null);
        await users.ResetAccessFailedCountAsync(user);
        return new(PasswordResetStatus.Succeeded, AccountDirectory.ToRef(user), []);
    }

    private async Task<ApplicationUser> RequireAsync(string accountId) =>
        await users.FindByIdAsync(accountId) ?? throw new InvalidOperationException("Konto nicht gefunden.");
}
