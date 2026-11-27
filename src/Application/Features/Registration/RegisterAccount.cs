using App.Application.Abstractions;
using App.Domain.Accounts;

namespace App.Application.Features.Registration;

public record RegisterAccount(
    string? Email, string? Password, string? Language, string? Theme, string? ColorTheme = null)
{
    public override string ToString() => nameof(RegisterAccount); // keine Inhalte in Logs
}

public record RegistrationAccepted;

/// <summary>Codes: "email.invalid", "password.tooShort", "password.invalid".</summary>
public record RegistrationRejected(IReadOnlyList<string> Errors);

public union RegisterAccountResult(RegistrationAccepted, RegistrationRejected);

public static class RegisterAccountHandler
{
    /// <summary>
    /// Prüft nur die Eingaben. Ob die Adresse vergeben ist, wird erst nach der Antwort geklärt, damit deren
    /// Dauer nichts darüber verrät.
    /// </summary>
    public static async Task<RegisterAccountResult> Handle(
        RegisterAccount command, IAccountDirectory accounts, IRegistrationQueue queue)
    {
        var errors = new List<string>();
        if (!EmailAddress.TryCreate(command.Email, out var email)) errors.Add("email.invalid");
        var password = command.Password ?? "";
        errors.AddRange(await accounts.ValidatePasswordAsync(password));
        if (errors.Count > 0) return new RegistrationRejected(errors);

        var theme = Enum.TryParse<Theme>(command.Theme, ignoreCase: true, out var t) && Enum.IsDefined(t) ? t : Theme.System;
        // Wie bei der Darstellung: Unbekanntes oder Fehlendes ergibt den Standard.
        var colorTheme = ColorThemes.TryParse(command.ColorTheme, out var chosen) ? chosen : Domain.Accounts.ColorTheme.Aurora;
        await queue.QueueAsync(new(email, password, Language.From(command.Language), theme, colorTheme));
        return new RegistrationAccepted();
    }
}
