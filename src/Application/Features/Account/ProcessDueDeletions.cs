using App.Application.Abstractions;
using App.Application.Features.Mail;
using App.Domain.Accounts;

namespace App.Application.Features.Account;

public record ProcessDueDeletions
{
    public override string ToString() => nameof(ProcessDueDeletions);
}

/// <summary>
/// Ergebnis eines Laufs. Nur Kennungen und Fehlerarten, nie Adressen oder Fehlertexte: Das Ergebnis geht ins Log.
/// </summary>
public record DeletionRun(IReadOnlyList<string> Deleted, IReadOnlyList<string> BlockedByLastAdministrator,
    IReadOnlyList<(string AccountId, string Error)> Failed);

public static class ProcessDueDeletionsHandler
{
    public static async Task<DeletionRun> Handle(ProcessDueDeletions command, IAccountDeletionStore deletions,
        IAdministrationStore administration, IPendingMail pending, IMailOutbox outbox, TimeProvider time)
    {
        List<string> deleted = [], blocked = [];
        List<(string, string)> failed = [];
        foreach (var due in await deletions.DueAsync(time.GetUtcNow()))
        {
            try
            {
                var done = await administration.ExclusiveAsync(due.AccountId, async () =>
                {
                    // Die Prüfung gilt für den Stand in der Sperre, nicht für den vom Abruf.
                    if (AccountDeletion.BlocksDeletion(due.IsAdministrator,
                            await administration.OtherActiveAdministratorExistsAsync(due.AccountId)))
                        return false;
                    // Erst die wartenden Nachrichten: Scheitert danach das Löschen, geht höchstens eine alte Mitteilung
                    // verloren. Umgekehrt blieben Nachrichten an eine Adresse liegen, zu der es kein Konto mehr gibt.
                    await pending.DiscardForAsync(due.Email);
                    await deletions.DeleteAsync(due.AccountId);
                    return true;
                });
                if (!done) { blocked.Add(due.AccountId); continue; }
                deleted.Add(due.AccountId);
                await outbox.QueueAsync(new(AccountMailKind.AccountDeleted, due.Email, due.LanguageCode));
            }
            // Ein Konto darf die übrigen nicht aufhalten; der nächste Lauf versucht es erneut.
            catch (Exception e) when (e is not OperationCanceledException)
            {
                failed.Add((due.AccountId, e.GetType().Name));
            }
        }
        return new(deleted, blocked, failed);
    }
}
