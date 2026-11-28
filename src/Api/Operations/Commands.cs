using App.Api.Delivery;
using App.Infrastructure;
using App.Infrastructure.Database;
using App.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Wolverine.Persistence.Durability;

namespace App.Api.Operations;

/// <summary>Befehle, die dasselbe Image statt der API ausführt.</summary>
public static class Commands
{
    /// <summary>Wendet nur die Migrationen an. Eigener Schritt vor dem Start der API.</summary>
    public static async Task<int> MigrateAsync(IConfiguration configuration, TextWriter? output = null, bool production = false)
    {
        output ??= Console.Out;
        if (production && DatabaseConnection.Problem(configuration.GetConnectionString("appdb")) is { } problem)
        {
            await output.WriteLineAsync($"Schema konnte nicht aktualisiert werden: {problem}");
            return 1;
        }
        var role = configuration["Database:ApiRole"];
        if ((production || role is not null) && !ApiRoleGrants.IsValidName(role))
        {
            await output.WriteLineAsync(
                "Schema konnte nicht aktualisiert werden: Database:ApiRole fehlt oder ist kein zulässiger Name.");
            return 1;
        }
        var backupRole = configuration["Database:BackupRole"];
        if (backupRole is not null && !ApiRoleGrants.IsValidName(backupRole))
        {
            await output.WriteLineAsync(
                "Schema konnte nicht aktualisiert werden: Database:BackupRole ist kein zulässiger Name.");
            return 1;
        }
        try
        {
            // Über den Container statt "new": Die Identity-Schemaversion 3 kommt aus den IdentityOptions.
            // Ohne sie entstünde ein anderes Modell als das der Migrationen.
            var services = new ServiceCollection().AddLogging();
            services.AddDbContext<AppDbContext>(o => o.UseNpgsql(configuration.GetConnectionString("appdb")));
            services.AddAccountIdentity();
            await using var provider = services.BuildServiceProvider();
            await using var scope = provider.CreateAsyncScope();
            var database = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            if (await RestoreState.ReadAsync(database) == RestorePhase.Incomplete)
            {
                await output.WriteLineAsync("Schema konnte nicht aktualisiert werden: Die Wiederherstellung ist "
                    + "unvollständig. Das Ziel neu anlegen und erneut wiederherstellen.");
                return 1;
            }
            await database.Database.MigrateAsync();
            // Nach den Migrationen, vor den Rechten: So erfassen sie auch die Tabellen der Zustellung.
            using (var storage = DeliverySetup.StorageHost(configuration.GetConnectionString("appdb")!))
                await storage.Services.GetRequiredService<IMessageStore>().Admin.MigrateAsync();
            if (role is not null) await ApiRoleGrants.ApplyAsync(database, role);
            if (backupRole is not null) await BackupRoleGrants.ApplyAsync(database, backupRole);
            if (await RestoreState.ReadAsync(database) == RestorePhase.ResetPending)
            {
                await output.WriteLineAsync("Wiederhergestellter Stand: wartet eine Minute, bis alte Sitzungen geprüft werden.");
                await Task.Delay(RestoreState.SessionCheckDelay);
                await RestoreState.CompleteAsync(database);
                await output.WriteLineAsync("Wiederhergestellter Stand: Anmeldungen und gespeicherte Nachrichten zurückgesetzt.");
            }
            await output.WriteLineAsync("Schema ist aktuell.");
            return 0;
        }
        catch (Exception e)
        {
            await output.WriteLineAsync($"Schema konnte nicht aktualisiert werden: {Describe(e)}");
            return 1;
        }
    }

    // Meldungen von Treibern können Verbindungsdaten enthalten; nur die Antwort des Datenbankservers ist unbedenklich.
    internal static string Describe(Exception e) => e switch
    {
        PostgresException server => $"{server.SqlState}: {server.MessageText}",
        _ => $"{e.GetType().Name} (Verbindung und Datenbank prüfen)",
    };

    /// <summary>Für die Prüfung des Containers; das Image enthält kein weiteres Werkzeug dafür.</summary>
    public static async Task<int> CheckAsync(IConfiguration configuration)
    {
        var port = configuration.GetValue<int?>("Health:Port") ?? 8081;
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(3) };
        using var request = new HttpRequestMessage(HttpMethod.Get, $"http://127.0.0.1:{port}/health");
        // Die Hostprüfung der API lässt nur ihre eigenen Namen zu.
        if (Uri.TryCreate(configuration["App:PublicUrl"], UriKind.Absolute, out var url)) request.Headers.Host = url.Host;
        try
        {
            using var response = await http.SendAsync(request);
            return response.IsSuccessStatusCode ? 0 : 1;
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException)
        {
            return 1;
        }
    }
}
