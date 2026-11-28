using App.Application.Abstractions;
using App.Application.Features.Mail;
using App.Domain.Accounts;

namespace App.Application.Features.Registration;

public record ResendConfirmation(string? Email)
{
    public override string ToString() => nameof(ResendConfirmation); // keine Inhalte in Logs
}

public static class ResendConfirmationHandler
{
    public static async Task Handle(
        ResendConfirmation command, IAccountDirectory accounts, IMailOutbox outbox, MailQuota quota)
    {
        if (EmailAddress.TryCreate(command.Email, out var email)
            && await accounts.FindByEmailAsync(email) is { Confirmed: false } account
            && quota.TryTake(AccountMailKind.Confirmation, account.Email))
            await ConfirmationMail.QueueAsync(account, outbox);
    }
}

public static class ConfirmationMail
{
    public static Task QueueAsync(AccountRef account, IMailOutbox outbox) =>
        outbox.QueueAsync(new(AccountMailKind.Confirmation, account.Email, account.Language.Code, account.Id));
}
