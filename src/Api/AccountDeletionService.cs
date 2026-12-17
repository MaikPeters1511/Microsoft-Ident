using App.Application.Features.Account;
using Wolverine;

namespace App.Api;

/// <summary>Wie oft der Dienst nach fälligen Löschungen sucht. Nur häufiger als stündlich ist zulässig.</summary>
public static class DeletionInterval
{
    public static readonly TimeSpan Default = TimeSpan.FromHours(1);

    public static TimeSpan From(IConfiguration configuration)
    {
        var interval = configuration.GetValue("Deletion:Interval", Default);
        // Eine längere Frist könnte Löschungen unbemerkt verzögern; die Spezifikation verspricht höchstens 1 Stunde.
        if (interval <= TimeSpan.Zero || interval > Default)
            throw new InvalidOperationException("Deletion:Interval muss größer als 0 und höchstens 1 Stunde sein.");
        return interval;
    }
}

public static class DeletionLog
{
    /// <summary>Nur Kennungen und Fehlerarten, nie Adressen oder Fehlertexte.</summary>
    public static void Write(ILogger logger, DeletionRun run)
    {
        foreach (var id in run.Deleted) logger.LogInformation("Konto gelöscht: {AccountId}.", id);
        foreach (var id in run.BlockedByLastAdministrator)
            logger.LogError("Löschung nicht möglich, letzter Administrator: {AccountId}.", id);
        foreach (var (id, error) in run.Failed)
            logger.LogError("Löschung gescheitert: {AccountId} ({Error}).", id, error);
    }
}

/// <summary>
/// Löscht fällige Konten im Hintergrund. Läuft kurz nach dem Start und danach in festem Abstand; was während eines
/// Ausfalls fällig wurde, wird deshalb nach dem Start nachgeholt.
/// </summary>
public sealed class AccountDeletionService(IServiceScopeFactory scopes, IConfiguration configuration, TimeProvider time,
    ILogger<AccountDeletionService> logger) : BackgroundService
{
    private static readonly TimeSpan FirstRun = TimeSpan.FromMinutes(1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var interval = DeletionInterval.From(configuration);
        var delay = interval < FirstRun ? interval : FirstRun;
        while (!stoppingToken.IsCancellationRequested)
        {
            await Task.Delay(delay, time, stoppingToken);
            delay = interval;
            try
            {
                using var scope = scopes.CreateScope();
                var run = await scope.ServiceProvider.GetRequiredService<IMessageBus>()
                    .InvokeAsync<DeletionRun>(new ProcessDueDeletions(), stoppingToken);
                DeletionLog.Write(logger, run);
            }
            // Ein Fehler hier darf die Anwendung nicht beenden; der nächste Lauf versucht es erneut.
            catch (Exception e) when (e is not OperationCanceledException)
            {
                logger.LogError("Fällige Löschungen konnten nicht verarbeitet werden ({Error}).", e.GetType().Name);
            }
        }
    }
}
