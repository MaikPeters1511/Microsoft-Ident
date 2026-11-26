using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace App.Infrastructure.Identity;

/// <summary>
/// Entfernt alte Zählstände im Hintergrund. Nicht während der Anmeldung: Das kostete nur unbekannte Adressen Zeit.
/// </summary>
public sealed class UnknownSignInCleanup(IServiceScopeFactory scopes, TimeProvider time,
    ILogger<UnknownSignInCleanup> logger) : BackgroundService
{
    // Kurz nach dem Start, damit auch bei häufigen Neustarts aufgeräumt wird; danach stündlich.
    private static readonly TimeSpan FirstRun = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan Interval = TimeSpan.FromHours(1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var delay = FirstRun;
        while (!stoppingToken.IsCancellationRequested)
        {
            await Task.Delay(delay, time, stoppingToken);
            delay = Interval;
            try
            {
                using var scope = scopes.CreateScope();
                await UnknownSignInStore.RemoveExpiredAsync(
                    scope.ServiceProvider.GetRequiredService<AppDbContext>(), time.GetUtcNow(), stoppingToken);
            }
            // Ein Fehler hier darf die Anwendung nicht beenden; der nächste Lauf versucht es erneut.
            catch (Exception e) when (e is not OperationCanceledException)
            {
                logger.LogError(e, "Alte Zählstände konnten nicht entfernt werden.");
            }
        }
    }
}
