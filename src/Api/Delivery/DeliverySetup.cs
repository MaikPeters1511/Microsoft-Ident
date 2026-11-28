using App.Application.Features.Mail;
using JasperFx;
using JasperFx.Core;
using Wolverine;
using Wolverine.Persistence.Durability;
using Wolverine.Postgresql;

namespace App.Api.Delivery;

/// <summary>Dauerhafte Zustellung. Nur die Mail wird gespeichert.</summary>
public static class DeliverySetup
{
    /// <summary>So lange bleibt Gescheitertes sichtbar.</summary>
    public static readonly TimeSpan Retention = TimeSpan.FromDays(7);

    // Der letzte Abstand wiederholt sich, bis die Anwendung nach 24 Stunden aufgibt.
    private static readonly TimeSpan[] RetryDelays =
        [10.Seconds(), 1.Minutes(), 5.Minutes(), 15.Minutes(), 30.Minutes(), 1.Hours()];

    public static void UseDeliveryRules(this WolverineOptions options)
    {
        options.LocalQueueFor<AccountMail>().UseDurableInbox();
        options.Policies.Add(new DeliveryPolicy(RetryDelays));
    }

    /// <remarks>Schema "public": Es gehört dem Konto des Schemaschritts; die Rechte aus Etappe 2 genügen.</remarks>
    public static void UseStorage(this WolverineOptions options, string connectionString, bool createStorage)
    {
        options.PersistMessagesWithPostgresql(connectionString, "public");
        options.AutoBuildMessageStorageOnStartup = createStorage ? AutoCreate.CreateOrUpdate : AutoCreate.None;
        // Eine Instanz: Offene Nachrichten werden nach einem Abbruch sofort wieder übernommen.
        options.Durability.Mode = DurabilityMode.Solo;
        options.Durability.DeadLetterQueueExpirationEnabled = true;
        options.Durability.DeadLetterQueueExpiration = Retention;
    }

    /// <summary>Nur für den Speicher, etwa in Befehlen. Wird nie gestartet.</summary>
    public static IHost StorageHost(string connectionString)
    {
        var builder = Host.CreateApplicationBuilder();
        builder.Logging.ClearProviders(); // Meldungen des Treibers können Verbindungsdaten enthalten.
        builder.UseWolverine(options =>
        {
            options.Discovery.DisableConventionalDiscovery();
            options.UseStorage(connectionString, createStorage: false);
        });
        return builder.Build();
    }
}
