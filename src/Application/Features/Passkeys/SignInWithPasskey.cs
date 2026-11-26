using App.Application.Abstractions;

namespace App.Application.Features.Passkeys;

public record CreatePasskeyRequestOptions;

public static class CreatePasskeyRequestOptionsHandler
{
    public static Task<string> Handle(CreatePasskeyRequestOptions query, IPasskeyService passkeys) =>
        passkeys.RequestOptionsAsync();
}

public record SignInWithPasskey(string? CredentialJson)
{
    public override string ToString() => nameof(SignInWithPasskey); // keine Inhalte in Logs
}

public static class SignInWithPasskeyHandler
{
    /// <summary>Konto und geprüfter Stand, oder null. Die automatische Sperre gilt hier bewusst nicht.</summary>
    public static async Task<VerifiedSignIn?> Handle(
        SignInWithPasskey command, IAccountDirectory accounts, IPasskeyService passkeys)
    {
        if (!PasskeyInput.IsPlausible(command.CredentialJson)
            || await passkeys.VerifyAssertionAsync(command.CredentialJson!) is not { } verified)
            return null;
        // Die Prüfung durch Identity berücksichtigt den Kontostatus nicht.
        return await accounts.FindByIdAsync(verified.AccountId) is { Confirmed: true, Blocked: false } ? verified : null;
    }
}
