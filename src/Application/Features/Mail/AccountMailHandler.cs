using App.Application.Abstractions;

namespace App.Application.Features.Mail;

public static class AccountMailHandler
{
    /// <summary>So lange ab der Annahme wird zugestellt.</summary>
    public static readonly TimeSpan Window = TimeSpan.FromHours(24);

    public static async Task Handle(AccountMail mail, IMailSender sender, IAccountDirectory accounts,
        ICredentialService credentials, PublicUrl url, TimeProvider time, CancellationToken ct)
    {
        try
        {
            string? link = null;
            if (mail.Kind is AccountMailKind.Confirmation or AccountMailKind.PasswordReset)
            {
                // Erst jetzt: So liegt nie ein Token gespeichert, und seine Gültigkeit beginnt mit dem Versand.
                link = await LinkAsync(mail, accounts, credentials, url);
                if (link is null) return; // Der Anlass ist entfallen.
            }
            var (subject, body) = MailTexts.Render(mail, link);
            await sender.SendAsync(mail.To, subject, body, ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (MailRejectedException e) { throw new DeliveryFailedException(e.Message.TrimEnd('.'), e); }
        catch (Exception e)
        {
            if (time.GetUtcNow() - mail.AcceptedAt >= Window)
                throw new DeliveryFailedException($"Frist abgelaufen ({e.GetType().Name})", e);
            throw new DeliveryDeferredException(e);
        }
    }

    private static async Task<string?> LinkAsync(
        AccountMail mail, IAccountDirectory accounts, ICredentialService credentials, PublicUrl url)
    {
        if (mail.AccountId is null || await accounts.FindByIdAsync(mail.AccountId) is not { } account) return null;
        string path, token;
        if (mail.Kind == AccountMailKind.Confirmation)
        {
            if (account.Confirmed) return null;
            (path, token) = ("/confirm-email", await accounts.CreateConfirmationTokenAsync(account));
        }
        else (path, token) = ("/reset-password", await credentials.CreatePasswordResetTokenAsync(account));
        return new Uri(url.Value,
            $"{path}?accountId={Uri.EscapeDataString(account.Id)}&token={Uri.EscapeDataString(token)}").AbsoluteUri;
    }
}
