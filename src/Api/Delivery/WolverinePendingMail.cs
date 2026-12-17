using System.Text.Json;
using App.Application.Abstractions;
using App.Application.Features.Mail;
using Wolverine.Persistence.Durability;
using Wolverine.Persistence.Durability.DeadLetterManagement;
using JasperFx.Core;
using Wolverine.Runtime;

namespace App.Api.Delivery;

/// <summary>
/// Entfernt gespeicherte, noch nicht zugestellte Nachrichten (Eingangsbox und gescheiterte) nach Empfänger.
/// Der Inhalt einer Nachricht ist ihr <see cref="AccountMail"/> als JSON; nach der Adresse kann nur gefiltert werden,
/// wer sie liest.
/// </summary>
public sealed class WolverinePendingMail(IWolverineRuntime runtime) : IPendingMail
{
    public async Task<int> DiscardForAsync(string email)
    {
        var store = runtime.Storage;
        var removed = 0;
        foreach (var envelope in await store.Admin.AllIncomingAsync())
        {
            if (envelope.Data is not { } data || !IsFor(data, email)) continue;
            await store.Inbox.DeleteIncomingEnvelopeAsync(envelope);
            removed++;
        }
        // Gescheiterte Nachrichten sind auch nicht zugestellt: Die Adresse gehört bald niemandem mehr.
        var failed = (await store.DeadLetters.QueryAsync(
            new DeadLetterEnvelopeQuery(TimeRange.AllTime()) { PageSize = 10_000 }, default)).Envelopes
            .Where(l => l.Envelope.Data is { } data && IsFor(data, email)).Select(l => l.Id).ToArray();
        if (failed.Length > 0)
        {
            await store.DeadLetters.DiscardAsync(
                new DeadLetterEnvelopeQuery(TimeRange.AllTime()) { MessageIds = failed }, default);
            removed += failed.Length;
        }
        return removed;
    }

    private static bool IsFor(byte[] data, string email) =>
        JsonSerializer.Deserialize<AccountMail>(data, JsonSerializerOptions.Web) is { } mail
        && string.Equals(mail.To, email, StringComparison.OrdinalIgnoreCase);
}
