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
    public static async Task Handle(RequestPasswordReset command, IAccountDirectory accounts,
        ICredentialService credentials, IMailOutbox outbox, PublicUrl url)
    {
        if (!EmailAddress.TryCreate(command.Email, out var email)
            || await accounts.FindByEmailAsync(email) is not { } account)
            return;
        var token = await credentials.CreatePasswordResetTokenAsync(account);
        var link = new Uri(url.Value,
            $"/reset-password?accountId={Uri.EscapeDataString(account.Id)}&token={Uri.EscapeDataString(token)}");
        await outbox.QueueAsync(new(AccountMailKind.PasswordReset, account.Email, account.Language.Code, link.AbsoluteUri));
    }
}
