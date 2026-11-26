using App.Application.Abstractions;
using App.Application.Features.Mail;
using App.Application.Features.Session;

namespace App.Application.Features.Profile;

public record ChangePassword(string AccountId, string? CurrentPassword, string? NewPassword)
{
    public override string ToString() => nameof(ChangePassword); // keine Inhalte in Logs
}

public static class ChangePasswordHandler
{
    public static async Task<ChangePasswordOutcome> Handle(ChangePassword command, IAccountDirectory accounts,
        ICredentialService credentials, IProfileStore profiles, IMailOutbox outbox, AttemptSlot slot)
    {
        var wrong = new ChangePasswordOutcome(ChangePasswordStatus.WrongPassword, []);
        var current = command.CurrentPassword ?? "";
        if (current.Length is 0 or > 128
            || await accounts.FindByIdAsync(command.AccountId) is not { } account
            || !await PasswordGate.PassesAsync(account, current, accounts, credentials, outbox, slot))
            return wrong;

        var outcome = await profiles.ChangePasswordAsync(account.Id, current, command.NewPassword ?? "");
        if (outcome.Status == ChangePasswordStatus.Changed)
            await outbox.QueueAsync(new(AccountMailKind.PasswordChanged, account.Email, account.Language.Code, null));
        return outcome;
    }
}
