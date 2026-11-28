using App.Infrastructure.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace App.Infrastructure.Database;

/// <summary>Vor allen anderen Diensten: Ein noch nicht zurückgesetzter Stand nimmt keine Anfragen an.</summary>
public sealed class RestoreCheck(IServiceScopeFactory scopes) : IHostedLifecycleService
{
    public async Task StartingAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var database = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        if (await RestoreState.IsPendingAsync(database, cancellationToken))
            throw new InvalidOperationException(
                "Eine Wiederherstellung ist nicht abgeschlossen. Den Startbefehl ausführen (Schemaschritt).");
    }

    public Task StartAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    public Task StartedAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    public Task StoppingAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    public Task StoppedAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
