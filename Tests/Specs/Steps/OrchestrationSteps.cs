using App.Specs.Support;
using Aspire.Hosting;
using Reqnroll;

namespace App.Specs.Steps;

[Binding]
public sealed class OrchestrationSteps
{
    private DistributedApplication? _app;

    [Given(".NET 11 SDK, Node.js und laufendes Docker")]
    public void GivenToolchain() { } // fehlt etwas, schlägt der Start fehl

    [When("der AppHost gestartet wird")]
    public async Task WhenAppHostStarts() => _app = await AppUnderTest.GetAsync();

    [Then("sind folgende Dienste betriebsbereit")]
    public async Task ThenServicesAreHealthy(DataTable services)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(2));
        foreach (var row in services.Rows)
        {
            var state = await _app!.ResourceNotifications
                .WaitForResourceHealthyAsync(row["dienst"], timeout.Token);
            await Assert.That(state.Snapshot.State?.Text).IsEqualTo("Running");
        }
    }
}
