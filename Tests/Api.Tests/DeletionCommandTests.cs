using App.Api.Operations;
using Microsoft.Extensions.Configuration;

namespace App.Api.Tests;

public class DeletionCommandTests
{
    // "Prüfung der Löschungen ist nicht möglich"
    [Test]
    public async Task WithoutDatabase_ExitsTwo_WithoutSecrets()
    {
        var output = new StringWriter();
        var settings = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:appdb"] = "Host=127.0.0.1;Port=1;Database=appdb;Username=u;Password=sehr-geheim;Timeout=1",
        }).Build();

        var code = await DeletionCommands.RunAsync(settings, output);

        await Assert.That(code).IsEqualTo(2);
        await Assert.That(output.ToString()).Contains("nicht möglich").And.DoesNotContain("sehr-geheim");
    }

    [Test]
    public async Task Names_AreKnownToTheProgram() =>
        await Assert.That(DeletionCommands.Names).IsEquivalentTo(["account-deletions-check"]);
}
