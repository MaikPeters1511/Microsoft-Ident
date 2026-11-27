using App.Application.Abstractions;
using App.Domain.Accounts;

namespace App.Application.Features.Profile;

public record UpdatePreferences(string AccountId, string? Language, string? Theme, string? ColorTheme)
{
    public override string ToString() => nameof(UpdatePreferences); // keine Inhalte in Logs
}

public static class UpdatePreferencesHandler
{
    public static async Task<bool> Handle(UpdatePreferences command, IProfileStore profiles)
    {
        if (command.Language is not ("de" or "en")) return false;
        Theme? theme = command.Theme switch
        {
            "system" => Theme.System,
            "light" => Theme.Light,
            "dark" => Theme.Dark,
            _ => null,
        };
        if (theme is null || !ColorThemes.TryParse(command.ColorTheme, out var colorTheme)) return false;
        await profiles.SetPreferencesAsync(command.AccountId, Language.From(command.Language), theme.Value, colorTheme);
        return true;
    }
}
