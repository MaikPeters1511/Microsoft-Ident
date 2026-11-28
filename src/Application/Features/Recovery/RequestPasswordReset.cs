using App.Application.Abstractions;
using App.Application.Features.Mail;
using App.Domain.Accounts;

namespace App.Application.Features.Recovery;

public record RequestPasswordReset(string? Email)
{
    public override string ToString() => nameof(RequestPasswordReset); // keine Inhalte in Logs
}

public static class RequestPasswordResetHandler
{
    public static async Task Handle(
        RequestPasswordReset command, IAccountDirectory accounts, IMailOutbox outbox, MailQuota quota)
    {
        if (!EmailAddress.TryCreate(command.Email, out var email)
            || await accounts.FindByEmailAsync(email) is not { } account
            || !quota.TryTake(AccountMailKind.PasswordReset, account.Email))
            return;
        // Token und Link entstehen erst beim Versand.
        await outbox.QueueAsync(new(AccountMailKind.PasswordReset, account.Email, account.Language.Code, account.Id));
    }
}
