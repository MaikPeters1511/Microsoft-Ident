using App.Application.Abstractions;
using App.Domain.Accounts;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace App.Infrastructure.Identity;

public sealed class AccountDirectory(UserManager<ApplicationUser> users) : IAccountDirectory
{
    public Task<IReadOnlyList<string>> ValidatePasswordAsync(string password) =>
        PasswordRules.ValidateAsync(users, password);

    public async Task<AccountRef?> FindByEmailAsync(EmailAddress email) =>
        await users.FindByEmailAsync(email.Value) is { } user ? ToRef(user) : null;

    public async Task<AccountRef?> FindByIdAsync(string accountId) =>
        await users.FindByIdAsync(accountId) is { } user ? ToRef(user) : null;

    public async Task<bool> VerifyConfirmationTokenAsync(AccountRef account, string token) =>
        await users.FindByIdAsync(account.Id) is { } user
        && UrlToken.TryDecode(token, out var decoded)
        && await users.VerifyUserTokenAsync(user, ConfirmationTokenProvider.Name,
            UserManager<ApplicationUser>.ConfirmEmailTokenPurpose, decoded);

    public async Task<AccountRef?> TryCreateAsync(NewAccount account)
    {
        var user = new ApplicationUser
        {
            UserName = account.Email.Value,
            Email = account.Email.Value,
            Language = account.Language.Code,
            Theme = account.Theme,
            ColorTheme = account.ColorTheme,
        };
        try
        {
            var result = await users.CreateAsync(user, account.Password);
            if (result.Succeeded) return ToRef(user);
            if (result.Errors.Any(e => e.Code is nameof(IdentityErrorDescriber.DuplicateUserName)
                    or nameof(IdentityErrorDescriber.DuplicateEmail)))
                return null;
            throw new InvalidOperationException(
                $"Konto konnte nicht angelegt werden: {string.Join(", ", result.Errors.Select(e => e.Code))}");
        }
        catch (DbUpdateException exception)
            when (exception.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            return null; // paralleles Anlegen derselben Adresse
        }
    }

    public async Task<string> CreateConfirmationTokenAsync(AccountRef account)
    {
        var user = await users.FindByIdAsync(account.Id)
            ?? throw new InvalidOperationException("Konto nicht gefunden.");
        var token = await users.GenerateEmailConfirmationTokenAsync(user);
        return UrlToken.Encode(token);
    }

    public async Task<bool> ConfirmAsync(string accountId, string token)
    {
        var user = await users.FindByIdAsync(accountId);
        if (user is null || user.EmailConfirmed) return false;

        if (!UrlToken.TryDecode(token, out var decoded)) return false;

        if (!(await users.ConfirmEmailAsync(user, decoded)).Succeeded) return false;
        await users.UpdateSecurityStampAsync(user); // der Link wirkt nur einmal
        return true;
    }

    public void SpendPasswordHashTime(string password) =>
        users.PasswordHasher.HashPassword(new ApplicationUser(), password);

    internal static AccountRef ToRef(ApplicationUser user) =>
        new(user.Id, user.Email!, Language.From(user.Language), user.EmailConfirmed, user.TwoFactorEnabled,
            user.BlockedAt is not null, user.SecurityStamp ?? "", user.DeletionDueAt);
}
