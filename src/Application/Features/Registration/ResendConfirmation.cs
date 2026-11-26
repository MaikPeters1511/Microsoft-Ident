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
        ResendConfirmation command, IAccountDirectory accounts, IMailOutbox outbox, PublicUrl url, MailQuota quota)
    {
        if (EmailAddress.TryCreate(command.Email, out var email)
            && await accounts.FindByEmailAsync(email) is { Confirmed: false } account
            && quota.TryTake(AccountMailKind.Confirmation, account.Email))
            await ConfirmationMail.QueueAsync(account, accounts, outbox, url);
    }
}

public static class ConfirmationMail
{
    public static async Task QueueAsync(AccountRef account, IAccountDirectory accounts, IMailOutbox outbox, PublicUrl url)
    {
        var token = await accounts.CreateConfirmationTokenAsync(account);
        var link = new Uri(url.Value,
            $"/confirm-email?accountId={Uri.EscapeDataString(account.Id)}&token={Uri.EscapeDataString(token)}");
        await outbox.QueueAsync(new(AccountMailKind.Confirmation, account.Email, account.Language.Code, link.AbsoluteUri));
    }
}
