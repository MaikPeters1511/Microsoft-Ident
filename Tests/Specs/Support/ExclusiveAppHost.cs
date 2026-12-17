using Aspire.Hosting;
using Aspire.Hosting.ApplicationModel;
using Aspire.Hosting.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace App.Specs.Support;

/// <summary>
/// Das Frontend belegt den festen Port 4200. Testprojekte laufen als eigene Prozesse nebeneinander,
/// deshalb sichert eine Dateisperre den Port über Prozessgrenzen hinweg.
/// </summary>
public sealed class ExclusiveAppHost : IAsyncDisposable
{
    private readonly FileStream _lock;

    private ExclusiveAppHost(DistributedApplication app, FileStream portLock) => (Application, _lock) = (app, portLock);

    public DistributedApplication Application { get; }

    public static async Task<ExclusiveAppHost> StartAsync(string initialAdmin)
    {
        var portLock = await AcquireAsync(TimeSpan.FromMinutes(10));
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(5));
            var builder = await DistributedApplicationTestingBuilder.CreateAsync(
                typeof(App.AppHost.AppHostMarker),
                // Das Rate Limit selbst prüft Api.Tests mit eigener Einstellung.
                ["--Persistence:UseVolume=false", "--RateLimit:PermitLimit=10000",
                    "--Auth:SecurityStampInterval=00:00:02", "--Deletion:Interval=00:00:01",
                    $"--Admin:InitialEmail={initialAdmin}"],
                timeout.Token);
            var app = await builder.BuildAsync(timeout.Token);
            await app.StartAsync(timeout.Token);
            foreach (var resource in new[] { "api", "web", "mailpit" })
                await app.ResourceNotifications.WaitForResourceHealthyAsync(resource, timeout.Token);
            return new(app, portLock);
        }
        catch
        {
            await portLock.DisposeAsync();
            throw;
        }
    }

    /// <summary>Startet die API neu. Nur aufrufen, solange keine anderen Tests laufen.</summary>
    public static async Task RestartApiAsync(DistributedApplication app)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(2));
        var result = await app.Services.GetRequiredService<ResourceCommandService>()
            .ExecuteCommandAsync("api", KnownResourceCommands.RestartCommand, timeout.Token);
        if (!result.Success) throw new InvalidOperationException($"Neustart der API fehlgeschlagen: {result.Message}");
        await app.ResourceNotifications.WaitForResourceHealthyAsync("api", timeout.Token);
    }

    private static async Task<FileStream> AcquireAsync(TimeSpan patience)
    {
        var path = Path.Combine(Path.GetTempPath(), "app-tests-port-4200.lock");
        var deadline = DateTime.UtcNow + patience;
        while (true)
        {
            try
            {
                return new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            }
            catch (IOException) when (DateTime.UtcNow < deadline)
            {
                await Task.Delay(500);
            }
        }
    }

    public async ValueTask DisposeAsync()
    {
        await Application.DisposeAsync();
        await _lock.DisposeAsync();
    }
}
