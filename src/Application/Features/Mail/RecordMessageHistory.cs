using App.Application.Abstractions;
using App.Domain.Accounts;

namespace App.Application.Features.Mail;

/// <summary>
/// Folgt auf eine zugestellte Nachricht, als eigene Nachricht: Scheitert das Vermerken, sieht das nur das Log, und die
/// Zustellung wird deshalb nie wiederholt. Wird nicht gespeichert.
/// </summary>
public record RecordMessageHistory(string? AccountId, string To, AccountMailKind Kind)
{
    public override string ToString() => nameof(RecordMessageHistory); // keine Kennungen und Adressen in Logs
}

public static class RecordMessageHistoryHandler
{
    public static async Task Handle(RecordMessageHistory command, IAccountDirectory accounts, IMessageHistory history,
        TimeProvider time)
    {
        // Die meisten Nachrichten tragen keine Kennung; dann ordnet die Adresse das Konto zu.
        var account = command.AccountId is { } id ? await accounts.FindByIdAsync(id)
            : EmailAddress.TryCreate(command.To, out var email) ? await accounts.FindByEmailAsync(email) : null;
        if (account is null) return;
        await history.RecordAsync(account.Id, command.Kind, time.GetUtcNow());
    }
}
