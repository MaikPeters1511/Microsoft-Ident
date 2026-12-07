using App.Api.Operations;
using Microsoft.Extensions.Configuration;

namespace App.Api.Tests;

public class SessionCommandTests
{
    [Test]
    public async Task WithoutDatabase_NothingIsEnded_AndExitsTwo()
    {
        var output = new StringWriter();
        var settings = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:appdb"] = "Host=127.0.0.1;Port=1;Database=appdb;Username=u;Password=sehr-geheim;Timeout=1",
        }).Build();

        var code = await SessionCommands.RunAsync(settings, output);

        await Assert.That(code).IsEqualTo(2);
        await Assert.That(output.ToString()).Contains("nicht möglich").And.DoesNotContain("sehr-geheim");
    }
}
