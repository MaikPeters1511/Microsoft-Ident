using Aspire.Hosting;
using Aspire.Hosting.Testing;
using Reqnroll;

namespace App.Specs.Steps;

[Binding]
public sealed class OrchestrationSteps : IAsyncDisposable
{
    private readonly CancellationTokenSource _timeout = new(TimeSpan.FromMinutes(5));
    private DistributedApplication? _app;

    [Given(".NET 11 SDK, Node.js und laufendes Docker")]
    public void GivenToolchain() { } // fehlt etwas, schlägt der Start fehl

    [When("der AppHost gestartet wird")]
    public async Task WhenAppHostStarts()
    {
        var builder = await DistributedApplicationTestingBuilder
            .CreateAsync(typeof(App.AppHost.AppHostMarker), _timeout.Token);
        _app = await builder.BuildAsync(_timeout.Token);
        await _app.StartAsync(_timeout.Token);
    }

    [Then("sind folgende Dienste betriebsbereit")]
    public async Task ThenServicesAreHealthy(DataTable services)
    {
        foreach (var row in services.Rows)
        {
            var state = await _app!.ResourceNotifications
                .WaitForResourceHealthyAsync(row["dienst"], _timeout.Token);
            await Assert.That(state.Snapshot.State?.Text).IsEqualTo("Running");
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_app is not null) await _app.DisposeAsync();
        _timeout.Dispose();
    }
}
