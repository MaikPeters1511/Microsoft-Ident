using App.Application.Abstractions;

namespace App.Application.Features.Session;

/// <summary>AccountId und Stamp stammen ausschließlich aus dem Zwischenzustand der Sitzung, nie aus der Anfrage.</summary>
public record SignInWithSecondFactor(string? AccountId, string? Stamp, string? Code, bool IsRecoveryCode)
{
    public override string ToString() => nameof(SignInWithSecondFactor); // keine Inhalte in Logs
}

public static class SignInWithSecondFactorHandler
{
    public static async Task<bool> Handle(SignInWithSecondFactor command, IAccountDirectory accounts,
        ICredentialService credentials, ISecondFactorService factor, IMailOutbox outbox, AttemptSlot slot)
    {
        var code = command.Code?.Trim() ?? "";
        if (code.Length is 0 or > 64 || string.IsNullOrEmpty(command.AccountId)
            || await accounts.FindByIdAsync(command.AccountId) is not { Confirmed: true, TwoFactorEnabled: true, Blocked: false } account
            || account.Stamp != command.Stamp) // seit dem Passwortschritt geändert: nicht einmal den Code prüfen
            return false;

        var (passed, _) = await CredentialGate.TryAsync(account,
            () => command.IsRecoveryCode
                ? factor.RedeemRecoveryCodeAsync(account.Id, code)
                : factor.VerifyAuthenticatorCodeAsync(account.Id, code),
            resetFailuresOnSuccess: true, credentials, outbox, slot);
        // Stand ab der Kontosperre: erfasst, was zwischen Nachschlagen und Prüfung wirksam wurde.
        return passed && await accounts.FindByIdAsync(account.Id) is { Blocked: false } current
            && current.Stamp == command.Stamp;
    }
}
