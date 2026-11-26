using App.Application.Abstractions;
using App.Application.Features.Mail;
using App.Domain.Accounts;

namespace App.Application.Features.TwoFactor;

public enum DisableTwoFactorStatus { Disabled, NotEnabled, LastFactor }

public record DisableTwoFactor(string AccountId)
{
    public override string ToString() => nameof(DisableTwoFactor); // keine Inhalte in Logs
}

public static class DisableTwoFactorHandler
{
    public static async Task<DisableTwoFactorStatus> Handle(DisableTwoFactor command, IAccountDirectory accounts,
        ICredentialService credentials, IAdministrationStore administration, ISecondFactorService factor, IMailOutbox outbox)
    {
        if (await accounts.FindByIdAsync(command.AccountId) is not { } account)
            return DisableTwoFactorStatus.NotEnabled;

        var status = await credentials.ExclusiveAsync(account, async () =>
        {
            var details = await administration.FindAsync(account.Id)
                ?? throw new InvalidOperationException("Konto nicht gefunden.");
            if (!details.TwoFactorEnabled) return DisableTwoFactorStatus.NotEnabled;
            if (FactorProtection.WouldRemoveLastFactor(details.Roles.Contains(AccountRoles.Administrator),
                    details.PasskeyCount, twoFactorAfter: false))
                return DisableTwoFactorStatus.LastFactor;
            await factor.DisableAsync(account.Id);
            return DisableTwoFactorStatus.Disabled;
        });
        if (status == DisableTwoFactorStatus.Disabled)
            await outbox.QueueAsync(new(AccountMailKind.TwoFactorDisabled, account.Email, account.Language.Code, null));
        return status;
    }
}
