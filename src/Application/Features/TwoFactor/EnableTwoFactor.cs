using App.Application.Abstractions;
using App.Application.Features.Mail;
using App.Application.Features.Session;

namespace App.Application.Features.TwoFactor;

public record EnableTwoFactor(string AccountId, string? Code)
{
    public override string ToString() => nameof(EnableTwoFactor); // keine Inhalte in Logs
}

public static class EnableTwoFactorHandler
{
    /// <summary>Die Wiederherstellungscodes, oder null bei falschem Code oder falschem Zustand.</summary>
    public static async Task<IReadOnlyList<string>?> Handle(EnableTwoFactor command, IAccountDirectory accounts,
        ICredentialService credentials, ISecondFactorService factor, IMailOutbox outbox, AttemptSlot slot)
    {
        var code = command.Code?.Trim() ?? "";
        if (code.Length is 0 or > 64
            || await accounts.FindByIdAsync(command.AccountId) is not { TwoFactorEnabled: false } account)
            return null;

        var (passed, _) = await CredentialGate.TryAsync(account,
            () => factor.VerifyAuthenticatorCodeAsync(account.Id, code),
            resetFailuresOnSuccess: true, credentials, outbox, slot);
        if (!passed) return null;

        var codes = await factor.EnableAsync(account.Id);
        await outbox.QueueAsync(new(AccountMailKind.TwoFactorEnabled, account.Email, account.Language.Code, null));
        return codes;
    }
}
