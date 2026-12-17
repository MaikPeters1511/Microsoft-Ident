using App.Application.Abstractions;
using App.Domain.Accounts;

namespace App.Application.Features.Session;

public record SignInWithPassword(string? Email, string? Password)
{
    public override string ToString() => nameof(SignInWithPassword); // keine Inhalte in Logs
}

public record SignInAllowed(string AccountId, string Stamp);

public record SignInDenied;

/// <summary>Passwort richtig, der zweite Faktor steht noch aus. Es gibt noch keine Sitzung.</summary>
public record SecondFactorRequired(string AccountId, string Stamp);

public union SignInOutcome(SignInAllowed, SignInDenied, SecondFactorRequired);

public static class SignInWithPasswordHandler
{
    public static async Task<SignInOutcome> Handle(SignInWithPassword command,
        IAccountDirectory accounts, ICredentialService credentials, IMailOutbox outbox, IUnknownSignInStore unknown,
        AttemptSlot slot)
    {
        var password = command.Password ?? "";
        var valid = EmailAddress.TryCreate(command.Email, out var email);
        var account = valid ? await accounts.FindByEmailAsync(email) : null;

        // Überlange Eingaben begrenzen die Hash-Last.
        if (password.Length > 128)
        {
            accounts.SpendPasswordHashTime("");
            return new SignInDenied();
        }

        if (account is null)
        {
            if (valid) await UnknownAccountGate.SpendAsync(email, password, accounts, unknown, slot);
            else accounts.SpendPasswordHashTime(password);
            return new SignInDenied();
        }

        // Reihenfolge ist sicherheitsrelevant: erst das Passwort, dann der Kontostatus.
        if (!await PasswordGate.PassesAsync(account, password, accounts, credentials, outbox, slot))
            return new SignInDenied();

        // Die Kontosperre hat das Konto neu geladen; dieser Stand kennt eine Sperrung, die davor wirksam wurde.
        // Für spätere Änderungen wandert sein Security Stamp mit: Die Sitzung beginnt nur, wenn er dann noch gilt.
        // Unbestätigt, gesperrt oder in der Löschfrist hat keine eigene Meldung: Über Registrieren und Anmelden ließe sich sonst
        // erkennen, ob eine Adresse schon vergeben war.
        if (await accounts.FindByIdAsync(account.Id) is not { Blocked: false, Confirmed: true, DeletionPending: false } current)
            return new SignInDenied();
        account = current;

        return account.TwoFactorEnabled
            ? new SecondFactorRequired(account.Id, account.Stamp) : new SignInAllowed(account.Id, account.Stamp);
    }
}
