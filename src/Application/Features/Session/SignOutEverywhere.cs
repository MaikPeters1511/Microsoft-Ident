using App.Application.Abstractions;
using App.Application.Features.Mail;

namespace App.Application.Features.Session;

public record SignOutEverywhere(string AccountId)
{
    public override string ToString() => nameof(SignOutEverywhere); // keine Kennungen in Logs
}

public static class SignOutEverywhereHandler
{
    public static async Task Handle(SignOutEverywhere command, IAccountDirectory accounts, ISessionRevocation sessions,
        IMailOutbox outbox)
    {
        if (await accounts.FindByIdAsync(command.AccountId) is not { } account) return;
        await sessions.RevokeAsync(account.Id);
        await outbox.QueueAsync(new(AccountMailKind.SignedOutEverywhere, account.Email, account.Language.Code));
    }
}
