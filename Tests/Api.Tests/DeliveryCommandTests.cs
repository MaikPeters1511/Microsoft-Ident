using System.Text;
using App.Api.Operations;
using Microsoft.Extensions.Configuration;

namespace App.Api.Tests;

public class DeliveryCommandTests
{
    private static IConfiguration Unreachable() => new ConfigurationBuilder().AddInMemoryCollection(
        new Dictionary<string, string?>
        {
            ["ConnectionStrings:appdb"] = "Host=127.0.0.1;Port=1;Database=appdb;Username=u;Password=sehr-geheim;Timeout=1",
        }).Build();

    [Test]
    [Arguments("delivery-check")]
    [Arguments("delivery-retry")]
    [Arguments("delivery-discard")]
    public async Task WithoutDatabase_ExitsTwo(string command)
    {
        var output = new StringWriter();

        var code = await DeliveryCommands.RunAsync(command, Unreachable(), output);

        await Assert.That(code).IsEqualTo(2);
        await Assert.That(output.ToString()).Contains("nicht möglich").And.DoesNotContain("sehr-geheim");
    }

    // Ohne neuen Zeitpunkt gäbe die Anwendung eine alte Nachricht beim ersten Fehler sofort wieder auf.
    [Test]
    public async Task Renewing_StartsANewWindow_AndKeepsTheContent()
    {
        var old = Encoding.UTF8.GetBytes(
            """{"kind":1,"to":"a@example.test","languageCode":"de","accountId":"x","acceptedAt":"2026-01-01T00:00:00+00:00"}""");

        var renewed = Encoding.UTF8.GetString(DeliveryCommands.Renew(old, new(2026, 11, 27, 12, 0, 0, TimeSpan.Zero)));

        await Assert.That(renewed).Contains("2026-11-27T12:00:00").And.Contains("a@example.test").And.Contains("\"kind\":1");
    }
}
