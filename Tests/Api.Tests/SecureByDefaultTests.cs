using System.Net;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace App.Api.Tests;

public class SecureByDefaultTests
{
    [Test]
    public async Task UnknownEndpoint_WithoutSession_IsUnauthorized()
    {
        await using var factory = new WebApplicationFactory<Program>();
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/api/anything");

        await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.Unauthorized);
    }

    [Test]
    public async Task Health_IsAnonymous()
    {
        await using var factory = new WebApplicationFactory<Program>()
            .WithWebHostBuilder(builder => builder.UseEnvironment("Development"));
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/health");

        await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.OK);
    }

    [Test]
    public async Task Me_WithoutSession_IsUnauthorized_WithoutRedirect()
    {
        await using var factory = new WebApplicationFactory<Program>();
        using var client = factory.CreateClient(new() { AllowAutoRedirect = false, BaseAddress = new Uri("https://localhost") });

        var response = await client.GetAsync("/api/auth/me");

        await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.Unauthorized);
        await Assert.That(response.Headers.Location).IsNull();
    }

    [Test]
    public async Task Endpoints_RequireSession_ExceptExplicitlyAnonymous()
    {
        await using var factory = new WebApplicationFactory<Program>();
        using var client = factory.CreateClient(new() { BaseAddress = new Uri("https://localhost") });
        (await client.GetAsync("/api/auth/antiforgery")).EnsureSuccessStatusCode();

        var routes = factory.Services.GetRequiredService<EndpointDataSource>().Endpoints
            .OfType<RouteEndpoint>()
            .Where(e => e.Metadata.GetMetadata<IAllowAnonymous>() is null)
            .Select(e => "/" + e.RoutePattern.RawText!.TrimStart('/'))
            .ToList();

        await Assert.That(routes.Order()).IsEquivalentTo(new[]
        {
            "/api/auth/change-password", "/api/auth/logout", "/api/auth/me", "/api/auth/two-factor",
            "/api/auth/sign-out-everywhere", "/api/account/deletion", "/api/account/export",
            "/api/auth/passkeys", "/api/auth/passkeys/creation-options", "/api/auth/passkeys/register",
            "/api/auth/passkeys/{id}", "/api/auth/passkeys/{id}",
            "/api/auth/two-factor/disable", "/api/auth/two-factor/enable", "/api/auth/two-factor/recovery-codes",
            "/api/auth/two-factor/setup", "/api/profile", "/api/profile/display-name", "/api/profile/preferences",
            "/api/admin/users/search", "/api/admin/users/{id}",
            "/api/admin/users/{id}/administrator", "/api/admin/users/{id}/administrator",
            "/api/admin/users/{id}/block", "/api/admin/users/{id}/unblock",
            "/api/admin/users/{id}/reset-two-factor", "/api/admin/users/{id}/resend-confirmation",
        }.Order());
    }
}
