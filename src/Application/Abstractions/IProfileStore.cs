using App.Domain.Accounts;

namespace App.Application.Abstractions;

public record Profile(string Email, string? DisplayName, string Language, string Theme, IReadOnlyList<string> Roles,
    string ColorTheme);

public enum ChangePasswordStatus { Changed, WrongPassword, InvalidPassword }

public record ChangePasswordOutcome(ChangePasswordStatus Status, IReadOnlyList<string> Errors);

public interface IProfileStore
{
    Task<Profile> GetAsync(string accountId);

    Task SetDisplayNameAsync(string accountId, DisplayName name);

    Task SetPreferencesAsync(string accountId, Language language, Theme theme, ColorTheme colorTheme);

    /// <summary>Das aktuelle Passwort ist bereits über das PasswordGate geprüft.</summary>
    Task<ChangePasswordOutcome> ChangePasswordAsync(string accountId, string current, string next);
}
