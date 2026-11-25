using Aspire.Hosting;
using Aspire.Hosting.Testing;
using Reqnroll;

namespace App.Specs.Support;

/// <summary>
/// Genau ein AppHost je Testlauf: Das Frontend belegt den festen Port 4200.
/// Er startet erst beim ersten Zugriff.
/// </summary>
[Binding]
public static class AppUnderTest
{
    private static readonly Lazy<Task<DistributedApplication>> Instance = new(StartAsync);

    public static Task<DistributedApplication> GetAsync() => Instance.Value;

    [AfterTestRun]
    public static async Task StopAsync()
    {
        if (Instance.IsValueCreated && Instance.Value.IsCompletedSuccessfully)
            await (await Instance.Value).DisposeAsync();
    }

    private static async Task<DistributedApplication> StartAsync()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(5));
        var builder = await DistributedApplicationTestingBuilder.CreateAsync(
            typeof(App.AppHost.AppHostMarker),
            // Das Rate Limit selbst prüft Api.Tests mit eigener Einstellung.
            ["--Persistence:UseVolume=false", "--RateLimit:PermitLimit=10000", "--Auth:SecurityStampInterval=00:00:02",
                $"--Admin:InitialEmail={AdminFixture.InitialAddress}"],
            timeout.Token);
        var app = await builder.BuildAsync(timeout.Token);
        await app.StartAsync(timeout.Token);
        foreach (var resource in new[] { "api", "web", "mailpit" })
            await app.ResourceNotifications.WaitForResourceHealthyAsync(resource, timeout.Token);
        return app;
    }
}
