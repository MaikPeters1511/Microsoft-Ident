using App.Application.Abstractions;
using App.Domain.Accounts;

namespace App.Application.Features.Session;

public record SignInWithPassword(string? Email, string? Password)
{
    public override string ToString() => nameof(SignInWithPassword); // keine Inhalte in Logs
}

public record SignInAllowed(string AccountId);

public record SignInUnconfirmed;

public record SignInDenied;

/// <summary>Passwort richtig, der zweite Faktor steht noch aus. Es gibt noch keine Sitzung.</summary>
public record SecondFactorRequired(string AccountId);

public union SignInOutcome(SignInAllowed, SignInUnconfirmed, SignInDenied, SecondFactorRequired);

public static class SignInWithPasswordHandler
{
    public static async Task<SignInOutcome> Handle(SignInWithPassword command,
        IAccountDirectory accounts, ICredentialService credentials, IMailOutbox outbox)
    {
        var password = command.Password ?? "";
        var account = EmailAddress.TryCreate(command.Email, out var email)
            ? await accounts.FindByEmailAsync(email) : null;

        // Überlange Eingaben begrenzen die Hash-Last.
        if (account is null || password.Length > 128)
        {
            accounts.SpendPasswordHashTime(password.Length > 128 ? "" : password);
            return new SignInDenied();
        }

        // Reihenfolge ist sicherheitsrelevant: erst das Passwort, dann der Kontostatus.
        if (!await PasswordGate.PassesAsync(account, password, accounts, credentials, outbox))
            return new SignInDenied();

        // Die Kontosperre hat das Konto neu geladen; dieser Stand kennt eine Sperrung, die davor wirksam wurde.
        // Spätere Änderungen sieht er nicht. Eine solche Sitzung endet bei der nächsten Prüfung oder Änderung.
        // Nach dem Passwort und ohne eigene Meldung: Die Sperre ist von außen nicht erkennbar.
        if (await accounts.FindByIdAsync(account.Id) is not { Blocked: false } current) return new SignInDenied();
        account = current;

        if (!account.Confirmed) return new SignInUnconfirmed();
        return account.TwoFactorEnabled ? new SecondFactorRequired(account.Id) : new SignInAllowed(account.Id);
    }
}
