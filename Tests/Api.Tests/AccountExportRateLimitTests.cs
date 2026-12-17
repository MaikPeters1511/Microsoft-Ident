using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace App.Api.Tests;

public class AccountExportRateLimitTests
{
    // "Zu viele Exporte": Der Export teilt das Kontingent der übrigen Anmeldefunktionen.
    [Test]
    public async Task Export_IsRateLimited_LikeTheOtherAccountFunctions()
    {
        await using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
            builder.UseSetting("RateLimit:PermitLimit", "2"));
        using var client = factory.CreateClient(new() { BaseAddress = new Uri("https://localhost") });

        var statuses = new List<HttpStatusCode>();
        for (var i = 0; i < 4; i++) statuses.Add((await client.GetAsync("/api/account/export")).StatusCode);

        await Assert.That(statuses).IsEquivalentTo(new[]
        {
            HttpStatusCode.Unauthorized, HttpStatusCode.Unauthorized, HttpStatusCode.TooManyRequests, HttpStatusCode.TooManyRequests,
        });
    }
}
