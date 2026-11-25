using App.Application.Abstractions;

namespace App.Application.Features.TwoFactor;

public record BeginSetup(string AccountId)
{
    public override string ToString() => nameof(BeginSetup); // keine Inhalte in Logs
}

public static class BeginSetupHandler
{
    /// <summary>null, wenn 2FA bereits aktiv ist: Ein neuer Schlüssel würde die App aussperren.</summary>
    public static async Task<AuthenticatorSetup?> Handle(
        BeginSetup command, IAccountDirectory accounts, ISecondFactorService factor) =>
        await accounts.FindByIdAsync(command.AccountId) is { TwoFactorEnabled: false } account
            ? await factor.BeginSetupAsync(account.Id)
            : null;
}
