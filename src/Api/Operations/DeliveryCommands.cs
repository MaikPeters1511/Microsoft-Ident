using System.Text.Json;
using App.Api.Delivery;
using App.Application.Features.Delivery;
using App.Application.Features.Mail;
using App.Infrastructure;
using App.Infrastructure.Identity;
using JasperFx.Core;
using Microsoft.EntityFrameworkCore;
using Wolverine;
using Wolverine.Persistence.Durability;
using Wolverine.Persistence.Durability.DeadLetterManagement;

namespace App.Api.Operations;

/// <summary>Befehle für den Betrieb, im Container der API. Von außen nicht erreichbar.</summary>
public static class DeliveryCommands
{
    public static readonly string[] Names = ["delivery-check", "delivery-retry", "delivery-discard"];

    // Der Standard ist 100; mehr Einträge fielen sonst unbemerkt weg.
    private const int PageSize = 1000;

    public static async Task<int> RunAsync(string command, IConfiguration configuration, TextWriter? output = null,
        TimeProvider? time = null)
    {
        output ??= Console.Out;
        time ??= TimeProvider.System;
        try
        {
            var connection = configuration.GetConnectionString("appdb")!;
            using var storage = DeliverySetup.StorageHost(connection);
            var store = storage.Services.GetRequiredService<IMessageStore>();
            var services = new ServiceCollection().AddLogging();
            services.AddDbContext<AppDbContext>(o => o.UseNpgsql(connection));
            services.AddAccountIdentity();
            await using var provider = services.BuildServiceProvider();
            await using var scope = provider.CreateAsyncScope();
            var database = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            // Zuerst eine eigene Abfrage: Ohne Datenbank soll nichts anderes versucht werden.
            var registrations = await database.FailedRegistrations.AsNoTracking().ToListAsync();

            switch (command)
            {
                case "delivery-check":
                    var open = (await store.Admin.AllIncomingAsync()).Where(e => e.Status != EnvelopeStatus.Handled)
                        .Select(e => Read(e.Data!)).Select(m => new DeliveryItem(m.Kind.ToString(), m.AcceptedAt)).ToList();
                    var failed = (await store.DeadLetters.QueryAsync(Failed(10_000), default)).Envelopes
                        .Select(l => new DeliveryItem(Read(l.Envelope.Data!).Kind.ToString(), l.FailedAt ?? l.SentAt)).ToList();
                    var (healthy, lines) = DeliveryReport.Evaluate(new(open, failed,
                        [.. registrations.Select(r => new DeliveryItem(r.Error, r.At))]), time.GetUtcNow());
                    foreach (var line in lines) await output.WriteLineAsync(line);
                    return healthy ? 0 : 1;

                case "delivery-retry":
                    var seen = new HashSet<Guid>();
                    while (true)
                    {
                        var page = (await store.DeadLetters.QueryAsync(Failed(PageSize), default)).Envelopes
                            .Where(l => seen.Add(l.Id)).ToList();
                        if (page.Count == 0) break;
                        foreach (var letter in page)
                            await store.DeadLetters.EditAndReplayAsync(
                                letter.Id, Renew(letter.Envelope.Data!, time.GetUtcNow()), default);
                    }
                    await output.WriteLineAsync($"Erneut eingestellt: {seen.Count}.");
                    return 0;

                case "delivery-discard":
                    await store.DeadLetters.DiscardAsync(new DeadLetterEnvelopeQuery(TimeRange.AllTime()), default);
                    var removed = await database.FailedRegistrations.ExecuteDeleteAsync();
                    await output.WriteLineAsync($"Gescheitertes verworfen (Registrierungen: {removed}).");
                    return 0;

                default:
                    throw new InvalidOperationException("Unbekannter Befehl.");
            }
        }
        catch (Exception e)
        {
            await output.WriteLineAsync($"Prüfung oder Änderung nicht möglich: {Commands.Describe(e)}");
            return 2;
        }
    }

    // Bereits erneut Eingestelltes zählt nicht mehr als gescheitert.
    private static DeadLetterEnvelopeQuery Failed(int size) =>
        new(TimeRange.AllTime()) { PageSize = size, Replayable = false };

    private static AccountMail Read(byte[] data) =>
        JsonSerializer.Deserialize<AccountMail>(data, JsonSerializerOptions.Web)
        ?? throw new InvalidOperationException("Gespeicherte Nachricht ist nicht lesbar.");

    /// <summary>Dieselbe Nachricht mit neuer Frist.</summary>
    public static byte[] Renew(byte[] data, DateTimeOffset now) =>
        JsonSerializer.SerializeToUtf8Bytes(Read(data) with { AcceptedAt = now }, JsonSerializerOptions.Web);
}
