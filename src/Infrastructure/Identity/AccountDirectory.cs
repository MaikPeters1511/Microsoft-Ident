using System.Text;
using App.Application.Abstractions;
using App.Domain.Accounts;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace App.Infrastructure.Identity;

public sealed class AccountDirectory(UserManager<ApplicationUser> users) : IAccountDirectory
{
    private const int MaxPasswordLength = 128; // begrenzt die Hash-Last je Anfrage

    public async Task<IReadOnlyList<string>> ValidatePasswordAsync(string password)
    {
        if (password.Length > MaxPasswordLength) return ["password.invalid"];

        var codes = new HashSet<string>();
        foreach (var validator in users.PasswordValidators)
        {
            var result = await validator.ValidateAsync(users, new ApplicationUser(), password);
            foreach (var error in result.Errors)
                codes.Add(error.Code == nameof(IdentityErrorDescriber.PasswordTooShort)
                    ? "password.tooShort"
                    : "password.invalid");
        }
        return [.. codes];
    }

    public async Task<AccountRef?> FindByEmailAsync(EmailAddress email) =>
        await users.FindByEmailAsync(email.Value) is { } user ? ToRef(user) : null;

    public async Task<AccountRef?> TryCreateAsync(NewAccount account)
    {
        var user = new ApplicationUser
        {
            UserName = account.Email.Value,
            Email = account.Email.Value,
            Language = account.Language.Code,
            Theme = account.Theme,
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
        return WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(token));
    }

    public async Task<bool> ConfirmAsync(string accountId, string token)
    {
        var user = await users.FindByIdAsync(accountId);
        if (user is null || user.EmailConfirmed) return false;

        string decoded;
        try
        {
            decoded = Encoding.UTF8.GetString(WebEncoders.Base64UrlDecode(token));
        }
        catch (FormatException)
        {
            return false;
        }

        if (!(await users.ConfirmEmailAsync(user, decoded)).Succeeded) return false;
        await users.UpdateSecurityStampAsync(user); // der Link wirkt nur einmal
        return true;
    }

    public void SpendPasswordHashTime(string password) =>
        users.PasswordHasher.HashPassword(new ApplicationUser(), password);

    private static AccountRef ToRef(ApplicationUser user) =>
        new(user.Id, user.Email!, Language.From(user.Language), user.EmailConfirmed);
}
