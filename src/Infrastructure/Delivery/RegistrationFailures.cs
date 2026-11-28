using System.Collections.Concurrent;
using App.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace App.Infrastructure.Delivery;

/// <summary>Hält gescheiterte Registrierungen fest, sobald wieder gespeichert werden kann.</summary>
public sealed class RegistrationFailures(IServiceScopeFactory scopes, TimeProvider time,
    ILogger<RegistrationFailures> logger) : BackgroundService
{
    private const int Capacity = 1000;
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan Retention = TimeSpan.FromDays(7);
    private readonly ConcurrentQueue<FailedRegistration> _pending = new();

    public int Pending => _pending.Count;

    public void Add(Exception error)
    {
        if (_pending.Count < Capacity) _pending.Enqueue(new() { At = time.GetUtcNow(), Error = error.GetType().Name });
    }

    /// <summary>Speichert Wartendes und löscht Abgelaufenes. Aus der Warteschlange erst nach Erfolg.</summary>
    public async Task FlushAsync(CancellationToken ct)
    {
        using var scope = scopes.CreateScope();
        var database = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var batch = _pending.ToArray();
        if (batch.Length > 0)
        {
            database.FailedRegistrations.AddRange(batch);
            await database.SaveChangesAsync(ct);
            for (var i = 0; i < batch.Length; i++) _pending.TryDequeue(out _);
        }
        var cutoff = time.GetUtcNow() - Retention;
        await database.FailedRegistrations.Where(f => f.At < cutoff).ExecuteDeleteAsync(ct);
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            await Task.Delay(Interval, time, stoppingToken);
            try { await FlushAsync(stoppingToken); }
            // Ein Fehler darf die Anwendung nicht beenden; der nächste Lauf versucht es erneut.
            catch (Exception e) when (e is not OperationCanceledException)
            {
                logger.LogError(e, "Gescheiterte Registrierungen konnten nicht festgehalten werden.");
            }
        }
    }
}
