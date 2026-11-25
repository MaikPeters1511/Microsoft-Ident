using App.Application.Abstractions;

namespace App.Application.Features.Mail;

public static class AccountMailHandler
{
    public static Task Handle(AccountMail mail, IMailSender sender, CancellationToken ct)
    {
        var (subject, body) = MailTexts.Render(mail);
        return sender.SendAsync(mail.To, subject, body, ct);
    }
}
