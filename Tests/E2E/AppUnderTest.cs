using Aspire.Hosting;

namespace App.Specs.Support;

/// <summary>Gleicher Name wie in Specs, damit die geteilten Helfer ihn finden.</summary>
public static class AppUnderTest
{
    public const string InitialAdmin = "e2e-admin@example.test";

    private static readonly Lazy<Task<ExclusiveAppHost>> Instance =
        new(() => ExclusiveAppHost.StartAsync(InitialAdmin));

    public static async Task<DistributedApplication> GetAsync() => (await Instance.Value).Application;

    // Der Neustart für den ersten Administrator darf keine laufenden Tests treffen.
    [Before(TestSession)]
    public static Task PrepareAdministratorAsync() => App.E2E.StrongAdmin.EnsureAsync();

    [After(TestSession)]
    public static async Task StopAsync()
    {
        await App.E2E.Browsers.CloseAsync();
        if (Instance.IsValueCreated && Instance.Value.IsCompletedSuccessfully)
            await (await Instance.Value).DisposeAsync();
    }
}
