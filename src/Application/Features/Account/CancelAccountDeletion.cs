using App.Application.Abstractions;
using App.Application.Features.Mail;
using App.Application.Features.Session;

namespace App.Application.Features.Account;

public record CancelAccountDeletion(string? AccountId, string? Token, string? Password)
{
    public override string ToString() => nameof(CancelAccountDeletion); // keine Inhalte in Logs
}

/// <summary>WrongPassword gilt auch bei gesperrtem Konto.</summary>
public enum CancelAccountDeletionStatus { Cancelled, InvalidLink, WrongPassword }

public static class CancelAccountDeletionHandler
{
    // Der Link allein genügt nicht, so wie bei der Bestätigung: Wer nur den Link hat, hat noch nicht das Passwort.
    // Alle Gründe für einen ungültigen Link teilen sich eine Antwort: Sie verrät nicht, ob es das Konto je gab.
    public static async Task<CancelAccountDeletionStatus> Handle(CancelAccountDeletion command,
        IAccountDirectory accounts, ICredentialService credentials, IAdministrationStore administration,
        IAccountDeletionStore deletions, IMailOutbox outbox, AttemptSlot slot)
    {
        if (!AccountIdInput.IsPlausible(command.AccountId) || string.IsNullOrEmpty(command.Token)
            || await accounts.FindByIdAsync(command.AccountId!) is not { } account
            || await deletions.CurrentAsync(account.Id) is not { } current
            || deletions.ReadCancelToken(account.Id, command.Token) != current.Id)
            return CancelAccountDeletionStatus.InvalidLink;

        var password = command.Password ?? "";
        if (password.Length is 0 or > 128
            || !await PasswordGate.PassesAsync(account, password, accounts, credentials, outbox, slot))
            return CancelAccountDeletionStatus.WrongPassword;

        // In der Sperre der Verwaltung, damit sich Widerruf und Löschung nicht überholen.
        var cancelled = await administration.ExclusiveAsync(account.Id, () => deletions.CancelAsync(account.Id, current.Id));
        if (!cancelled) return CancelAccountDeletionStatus.InvalidLink;

        await outbox.QueueAsync(new(AccountMailKind.DeletionCancelled, account.Email, account.Language.Code, account.Id));
        return CancelAccountDeletionStatus.Cancelled;
    }
}
