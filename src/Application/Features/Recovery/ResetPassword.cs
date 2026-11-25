using App.Application.Abstractions;
using App.Application.Features.Mail;

namespace App.Application.Features.Recovery;

public record ResetPassword(string? AccountId, string? Token, string? Password)
{
    public override string ToString() => nameof(ResetPassword); // keine Inhalte in Logs
}

public static class ResetPasswordHandler
{
    public static async Task<PasswordResetOutcome> Handle(
        ResetPassword command, ICredentialService credentials, IMailOutbox outbox)
    {
        if (!AccountIdInput.IsPlausible(command.AccountId) || string.IsNullOrEmpty(command.Token))
            return new(PasswordResetStatus.InvalidLink, null, []);
        var outcome = await credentials.ResetPasswordAsync(command.AccountId!, command.Token, command.Password ?? "");
        if (outcome is { Status: PasswordResetStatus.Succeeded, Account: { } account })
            await outbox.QueueAsync(new(AccountMailKind.PasswordChanged, account.Email, account.Language.Code, null));
        return outcome;
    }
}
