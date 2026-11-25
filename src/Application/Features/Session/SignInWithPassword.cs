using App.Application.Abstractions;
using App.Domain.Accounts;

namespace App.Application.Features.Session;

public record SignInWithPassword(string? Email, string? Password);

public record SignInAllowed(string AccountId);

public record SignInUnconfirmed;

public record SignInDenied;

public union SignInOutcome(SignInAllowed, SignInUnconfirmed, SignInDenied);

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

        return account.Confirmed ? new SignInAllowed(account.Id) : new SignInUnconfirmed();
    }
}
