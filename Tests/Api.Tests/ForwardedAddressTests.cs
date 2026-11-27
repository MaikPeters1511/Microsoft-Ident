using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace App.Api.Tests;

public class ForwardedAddressTests
{
    private const string Proxy = "10.0.0.2";

    // Der Token-Abruf hat das Fünffache des Limits, hier also fünf Anfragen je Minute und Quelle.
    private static WebApplicationFactory<Program> Factory() => new WebApplicationFactory<Program>()
        .WithWebHostBuilder(builder =>
        {
            builder.UseSetting("Proxy:Address", Proxy).UseSetting("RateLimit:PermitLimit", "1");
            SimulatedConnection.Add(builder);
        });

    private static HttpClient Client(WebApplicationFactory<Program> factory) =>
        factory.CreateClient(new() { BaseAddress = new Uri("https://localhost") });

    private static async Task<HttpStatusCode> TokenAsync(HttpClient client, string source, string forwardedFor)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/auth/antiforgery");
        request.Headers.Add(SimulatedConnection.RemoteHeader, source);
        request.Headers.Add("X-Forwarded-For", forwardedFor);
        return (await client.SendAsync(request)).StatusCode;
    }

    [Test]
    public async Task Limit_CountsPerVisitor()
    {
        await using var factory = Factory();
        using var client = Client(factory);
        for (var i = 0; i < 5; i++)
            await Assert.That(await TokenAsync(client, Proxy, "203.0.113.1")).IsEqualTo(HttpStatusCode.NoContent);
        await Assert.That(await TokenAsync(client, Proxy, "203.0.113.1")).IsEqualTo(HttpStatusCode.TooManyRequests);

        await Assert.That(await TokenAsync(client, Proxy, "203.0.113.2")).IsEqualTo(HttpStatusCode.NoContent);
    }

    [Test]
    public async Task SpoofedHeader_FromAnotherSource_IsIgnored()
    {
        await using var factory = Factory();
        using var client = Client(factory);
        for (var i = 0; i < 5; i++)
            await Assert.That(await TokenAsync(client, "198.51.100.7", $"203.0.113.{i + 1}"))
                .IsEqualTo(HttpStatusCode.NoContent);

        await Assert.That(await TokenAsync(client, "198.51.100.7", "203.0.113.99"))
            .IsEqualTo(HttpStatusCode.TooManyRequests);
    }

    // Hängt ein Eingang an, statt zu überschreiben, zählt trotzdem nur sein eigener, letzter Eintrag.
    [Test]
    public async Task OnlyTheLastEntry_FromTheProxy_Counts()
    {
        await using var factory = Factory();
        using var client = Client(factory);
        for (var i = 0; i < 5; i++)
            await Assert.That(await TokenAsync(client, Proxy, $"1.2.3.{i + 1}, 203.0.113.1"))
                .IsEqualTo(HttpStatusCode.NoContent);

        await Assert.That(await TokenAsync(client, Proxy, "5.6.7.8, 203.0.113.1"))
            .IsEqualTo(HttpStatusCode.TooManyRequests);
    }
}
