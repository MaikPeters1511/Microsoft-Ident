using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace App.Api.Tests;

public class RequestProtectionTests
{
    private static readonly WebApplicationFactoryClientOptions Https = new() { BaseAddress = new Uri("https://localhost") };

    [Test]
    public async Task Post_WithoutAntiforgeryToken_IsRejected()
    {
        await using var factory = new WebApplicationFactory<Program>();
        using var client = factory.CreateClient(Https);

        var response = await client.PostAsync("/api/auth/anything", null);

        await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.BadRequest);
    }

    [Test]
    public async Task AnonymousAuthRequests_AboveLimit_AreRejected()
    {
        await using var factory = new WebApplicationFactory<Program>()
            .WithWebHostBuilder(builder => builder.UseSetting("RateLimit:PermitLimit", "2"));
        using var client = factory.CreateClient(Https);

        await client.GetAsync("/api/auth/antiforgery");
        await client.GetAsync("/api/auth/antiforgery");
        var third = await client.GetAsync("/api/auth/antiforgery");

        await Assert.That(third.StatusCode).IsEqualTo(HttpStatusCode.TooManyRequests);
    }
}
