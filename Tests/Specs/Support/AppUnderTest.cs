using Aspire.Hosting;
using Reqnroll;

namespace App.Specs.Support;

/// <summary>Genau ein AppHost je Testlauf. Er startet erst beim ersten Zugriff.</summary>
[Binding]
public static class AppUnderTest
{
    private static readonly Lazy<Task<ExclusiveAppHost>> Instance =
        new(() => ExclusiveAppHost.StartAsync(AdminFixture.InitialAddress));

    public static async Task<DistributedApplication> GetAsync() => (await Instance.Value).Application;

    // Der erste Administrator braucht einen Neustart; erst danach dürfen Scenarios parallel laufen.
    [BeforeTestRun]
    public static Task PrepareAdministratorAsync() => AdminFixture.InitialAsync();

    [AfterTestRun]
    public static async Task StopAsync()
    {
        if (Instance.IsValueCreated && Instance.Value.IsCompletedSuccessfully)
            await (await Instance.Value).DisposeAsync();
    }
}
