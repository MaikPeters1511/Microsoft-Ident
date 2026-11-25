using App.Application.Abstractions;
using App.Application.Features.Mail;

namespace App.Application.Features.TwoFactor;

public record RegenerateRecoveryCodes(string AccountId)
{
    public override string ToString() => nameof(RegenerateRecoveryCodes); // keine Inhalte in Logs
}

public static class RegenerateRecoveryCodesHandler
{
    public static async Task<IReadOnlyList<string>?> Handle(RegenerateRecoveryCodes command,
        IAccountDirectory accounts, ISecondFactorService factor, IMailOutbox outbox)
    {
        if (await accounts.FindByIdAsync(command.AccountId) is not { TwoFactorEnabled: true } account) return null;
        var codes = await factor.RegenerateRecoveryCodesAsync(account.Id);
        await outbox.QueueAsync(new(AccountMailKind.RecoveryCodesRegenerated, account.Email, account.Language.Code, null));
        return codes;
    }
}
