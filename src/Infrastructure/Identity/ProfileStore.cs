using App.Application.Abstractions;
using App.Domain.Accounts;
using Microsoft.AspNetCore.Identity;

namespace App.Infrastructure.Identity;

public sealed class ProfileStore(UserManager<ApplicationUser> users) : IProfileStore
{
    public async Task<Profile> GetAsync(string accountId)
    {
        var user = await RequireAsync(accountId);
        return new(user.Email!, user.DisplayName, user.Language, user.Theme.ToString().ToLowerInvariant(),
            AccountRoles.For(await users.IsInRoleAsync(user, AccountRoles.Administrator)), user.ColorTheme.Code());
    }

    public async Task SetDisplayNameAsync(string accountId, DisplayName name)
    {
        var user = await RequireAsync(accountId);
        user.DisplayName = name.Value;
        await SaveAsync(user);
    }

    public async Task SetPreferencesAsync(string accountId, Language language, Theme theme, ColorTheme colorTheme)
    {
        var user = await RequireAsync(accountId);
        user.Language = language.Code;
        user.Theme = theme;
        user.ColorTheme = colorTheme;
        await SaveAsync(user);
    }

    public async Task<ChangePasswordOutcome> ChangePasswordAsync(string accountId, string current, string next)
    {
        var errors = await PasswordRules.ValidateAsync(users, next);
        if (errors.Count > 0) return new(ChangePasswordStatus.InvalidPassword, errors);

        var result = await users.ChangePasswordAsync(await RequireAsync(accountId), current, next);
        return result.Succeeded
            ? new(ChangePasswordStatus.Changed, [])
            : new(ChangePasswordStatus.WrongPassword, []);
    }

    private async Task SaveAsync(ApplicationUser user)
    {
        if (!(await users.UpdateAsync(user)).Succeeded)
            throw new InvalidOperationException("Profil konnte nicht gespeichert werden.");
    }

    private async Task<ApplicationUser> RequireAsync(string accountId) =>
        await users.FindByIdAsync(accountId) ?? throw new InvalidOperationException("Konto nicht gefunden.");
}
