using App.Application.Abstractions;
using App.Application.Features.Mail;
using App.Domain.Accounts;

namespace App.Application.Features.Account;

/// <summary>AccountId stammt aus der Sitzung, nie aus der Anfrage.</summary>
public record RequestAccountDeletion(string AccountId)
{
    public override string ToString() => nameof(RequestAccountDeletion); // keine Kennungen in Logs
}

public enum RequestAccountDeletionStatus { Requested, LastAdministrator, NotFound }

public static class RequestAccountDeletionHandler
{
    public static async Task<RequestAccountDeletionStatus> Handle(RequestAccountDeletion command,
        IAccountDirectory accounts, IAdministrationStore administration, IAccountDeletionStore deletions,
        IMailOutbox outbox, TimeProvider time)
    {
        var id = command.AccountId;
        // Alles in der Sperre der Verwaltung: Zwei gleichzeitige Anträge zweier Administratoren sehen einander.
        var (status, request) = await administration.ExclusiveAsync(id, async () =>
        {
            if (await accounts.FindByIdAsync(id) is null)
                return (RequestAccountDeletionStatus.NotFound, (DeletionRequest?)null);
            var decision = AccountDeletion.Decide(
                alreadyRequested: await deletions.CurrentAsync(id) is not null,
                isActiveAdministrator: await administration.IsActiveAdministratorAsync(id),
                otherActiveAdministrator: await administration.OtherActiveAdministratorExistsAsync(id));
            return decision switch
            {
                DeletionRequestDecision.LastAdministrator => (RequestAccountDeletionStatus.LastAdministrator, null),
                // Ein zweiter Antrag verschiebt nichts und schickt nichts.
                DeletionRequestDecision.AlreadyRequested => (RequestAccountDeletionStatus.Requested, null),
                _ => (RequestAccountDeletionStatus.Requested, await deletions.BeginAsync(id, time.GetUtcNow())),
            };
        });

        // Erst nach der Transaktion: Ein zurückgerollter Antrag darf nicht angekündigt werden.
        if (request is not null && await accounts.FindByIdAsync(id) is { } account)
            await outbox.QueueAsync(new(AccountMailKind.DeletionRequested, account.Email, account.Language.Code,
                account.Id, DueAt: request.DueAt));
        return status;
    }
}
