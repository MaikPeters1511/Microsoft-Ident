using App.Application.Abstractions;

namespace App.Application.Features.Mail;

public static class AccountMailHandler
{
    /// <summary>So lange ab der Annahme wird zugestellt.</summary>
    public static readonly TimeSpan Window = TimeSpan.FromHours(24);

    /// <returns>Der Folgeschritt, den Verlauf zu vermerken; null, wenn nichts zu vermerken ist.</returns>
    public static async Task<RecordMessageHistory?> Handle(AccountMail mail, IMailSender sender, IAccountDirectory accounts,
        ICredentialService credentials, PublicUrl url, TimeProvider time, IAccountDeletionStore deletions,
        CancellationToken ct)
    {
        try
        {
            string? link = null;
            if (mail.Kind is AccountMailKind.Confirmation or AccountMailKind.PasswordReset or AccountMailKind.DeletionRequested)
            {
                // Erst jetzt: So liegt nie ein Token gespeichert, und seine Gültigkeit beginnt mit dem Versand.
                link = await LinkAsync(mail, accounts, credentials, deletions, url);
                if (link is null) return null; // Der Anlass ist entfallen.
            }
            var (subject, body) = MailTexts.Render(mail, link);
            await sender.SendAsync(mail.To, subject, body, ct);
            // Ohne Abfrage und außerhalb der Fehlerbehandlung: Ein Fehler beim Vermerken darf nie dazu führen,
            // dass die schon zugestellte Nachricht erneut versendet wird. Das Konto gibt es nach der Löschung nicht mehr.
            return mail.Kind == AccountMailKind.AccountDeleted ? null : new RecordMessageHistory(mail.AccountId, mail.To, mail.Kind);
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
        AccountMail mail, IAccountDirectory accounts, ICredentialService credentials, IAccountDeletionStore deletions,
        PublicUrl url)
    {
        if (mail.AccountId is null || await accounts.FindByIdAsync(mail.AccountId) is not { } account) return null;
        string path, token;
        if (mail.Kind == AccountMailKind.Confirmation)
        {
            if (account.Confirmed) return null;
            (path, token) = ("/confirm-email", await accounts.CreateConfirmationTokenAsync(account));
        }
        else if (mail.Kind == AccountMailKind.DeletionRequested)
        {
            // Ohne vorgemerkte Löschung (inzwischen widerrufen oder gelöscht) gibt es nichts mehr zu widerrufen.
            if (await deletions.CurrentAsync(account.Id) is not { } request) return null;
            (path, token) = ("/cancel-deletion", deletions.CreateCancelToken(account.Id, request));
        }
        else (path, token) = ("/reset-password", await credentials.CreatePasswordResetTokenAsync(account));
        return new Uri(url.Value,
            $"{path}?accountId={Uri.EscapeDataString(account.Id)}&token={Uri.EscapeDataString(token)}").AbsoluteUri;
    }
}
