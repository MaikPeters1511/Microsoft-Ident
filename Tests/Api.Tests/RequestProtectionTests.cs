using System.Net;
using System.Net.Http.Json;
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

    private static WebApplicationFactory<Program> WithLimit(int limit) => new WebApplicationFactory<Program>()
        .WithWebHostBuilder(builder => builder.UseSetting("RateLimit:PermitLimit", limit.ToString()));

    private static async Task<string> TokenAsync(HttpClient client)
    {
        var response = await client.GetAsync("/api/auth/antiforgery");
        response.EnsureSuccessStatusCode();
        var cookie = response.Headers.GetValues("Set-Cookie").Single(c => c.StartsWith("XSRF-TOKEN=", StringComparison.Ordinal));
        return Uri.UnescapeDataString(cookie.Split(';')[0]["XSRF-TOKEN=".Length..]);
    }

    // Eine ungültige Adresse endet im Handler ohne Datenbankzugriff.
    private static async Task<HttpStatusCode> ForgotPasswordAsync(HttpClient client, string token)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/auth/forgot-password")
        {
            Content = JsonContent.Create(new { email = "keine-adresse" }),
        };
        request.Headers.Add("X-XSRF-TOKEN", token);
        return (await client.SendAsync(request)).StatusCode;
    }

    [Test]
    public async Task AnonymousAuthRequests_AboveLimit_AreRejected()
    {
        await using var factory = WithLimit(2);
        using var client = factory.CreateClient(Https);
        var token = await TokenAsync(client);

        await ForgotPasswordAsync(client, token);
        await ForgotPasswordAsync(client, token);
        var third = await ForgotPasswordAsync(client, token);

        await Assert.That(third).IsEqualTo(HttpStatusCode.TooManyRequests);
    }

    // Die Prüfung greift vor der Autorisierung; ohne Sitzung genügt deshalb für den Nachweis.
    [Test]
    [Arguments("setup")]
    [Arguments("enable")]
    [Arguments("disable")]
    [Arguments("recovery-codes")]
    public async Task TwoFactorChanges_AboveLimit_AreRejected(string change)
    {
        await using var factory = WithLimit(1);
        using var client = factory.CreateClient(Https);
        var token = await TokenAsync(client);
        async Task<HttpStatusCode> SendAsync()
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, $"/api/auth/two-factor/{change}")
            {
                Content = JsonContent.Create(new { code = "000000" }),
            };
            request.Headers.Add("X-XSRF-TOKEN", token);
            return (await client.SendAsync(request)).StatusCode;
        }

        await Assert.That(await SendAsync()).IsEqualTo(HttpStatusCode.Unauthorized);
        await Assert.That(await SendAsync()).IsEqualTo(HttpStatusCode.TooManyRequests);
    }

    // Die SPA holt vor jedem POST ein Token; das darf das Kontingent der Anmeldefunktionen nicht verbrauchen.
    [Test]
    public async Task FetchingTokens_DoesNotConsumeTheAuthLimit()
    {
        await using var factory = WithLimit(2);
        using var client = factory.CreateClient(Https);

        for (var i = 0; i < 2; i++)
            await Assert.That(await ForgotPasswordAsync(client, await TokenAsync(client)))
                .IsEqualTo(HttpStatusCode.Accepted);
    }

    [Test]
    public async Task TokenEndpoint_HasItsOwnHigherLimit()
    {
        await using var factory = WithLimit(1);
        using var client = factory.CreateClient(Https);

        for (var i = 0; i < 5; i++) await TokenAsync(client);
        var sixth = await client.GetAsync("/api/auth/antiforgery");

        await Assert.That(sixth.StatusCode).IsEqualTo(HttpStatusCode.TooManyRequests);
    }
}
