using App.Application.Abstractions;
using App.Application.Features.Mail;

namespace App.Application.Features.TwoFactor;

public record DisableTwoFactor(string AccountId)
{
    public override string ToString() => nameof(DisableTwoFactor); // keine Inhalte in Logs
}

public static class DisableTwoFactorHandler
{
    public static async Task<bool> Handle(DisableTwoFactor command, IAccountDirectory accounts,
        ISecondFactorService factor, IMailOutbox outbox)
    {
        if (await accounts.FindByIdAsync(command.AccountId) is not { TwoFactorEnabled: true } account) return false;
        await factor.DisableAsync(account.Id);
        await outbox.QueueAsync(new(AccountMailKind.TwoFactorDisabled, account.Email, account.Language.Code, null));
        return true;
    }
}
