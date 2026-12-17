using System.Net;
using System.Security.Claims;
using System.Text.Encodings.Web;
using App.Application.Abstractions;
using App.Domain.Accounts;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace App.Api.Tests;

public class RecentAuthenticationTests
{
    // "Anmeldung liegt zu lange zurück": angemeldet, aber die Anmeldung ist 5:01 Minuten alt.
    [Test]
    [Arguments("POST", "/api/auth/passkeys/creation-options")]
    [Arguments("POST", "/api/auth/passkeys/register")]
    [Arguments("DELETE", "/api/auth/passkeys/abc")]
    [Arguments("POST", "/api/auth/two-factor/setup")]
    [Arguments("POST", "/api/auth/two-factor/enable")]
    [Arguments("POST", "/api/auth/two-factor/disable")]
    [Arguments("POST", "/api/auth/two-factor/recovery-codes")]
    [Arguments("POST", "/api/account/deletion")]
    [Arguments("GET", "/api/account/export")]
    public async Task SensitiveChange_WithOldSignIn_RequiresReauthentication(string method, string path)
    {
        await using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services =>
            {
                services.AddSingleton<ISessionService>(new OldSession(TimeSpan.FromSeconds(301)));
                services.AddAuthentication().AddScheme<AuthenticationSchemeOptions, SignedIn>("Test", null);
                services.PostConfigure<AuthenticationOptions>(o =>
                    o.DefaultScheme = o.DefaultAuthenticateScheme = o.DefaultChallengeScheme = "Test");
            }));
        using var client = factory.CreateClient(new() { BaseAddress = new Uri("https://localhost") });
        var tokenResponse = await client.GetAsync("/api/auth/antiforgery");
        var token = Uri.UnescapeDataString(tokenResponse.Headers.GetValues("Set-Cookie")
            .Single(c => c.StartsWith("XSRF-TOKEN=", StringComparison.Ordinal)).Split(';')[0]["XSRF-TOKEN=".Length..]);

        using var request = new HttpRequestMessage(new HttpMethod(method), path)
        {
            Content = new StringContent("{}", System.Text.Encoding.UTF8, "application/json"),
        };
        request.Headers.Add("X-XSRF-TOKEN", token);
        var response = await client.SendAsync(request);

        await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.Forbidden);
        await Assert.That(await response.Content.ReadAsStringAsync()).Contains("auth.reauthentication_required");
    }

    private sealed class OldSession(TimeSpan age) : ISessionService
    {
        public Task<SessionInfo?> CurrentAsync() =>
            Task.FromResult<SessionInfo?>(new(SignInMethod.Password, DateTimeOffset.UtcNow - age));

        public Task<bool> StartAsync(string accountId, SignInMethod method, string stamp) => throw new NotSupportedException();
        public Task RefreshAsync(string accountId) => throw new NotSupportedException();
        public Task EndAsync() => throw new NotSupportedException();
        public Task<bool> IsStillValidAsync() => Task.FromResult(true);
        public Task StartPendingSecondFactorAsync(string accountId, string stamp) => throw new NotSupportedException();
        public Task<PendingSignIn?> PendingAsync() => throw new NotSupportedException();
        public Task EndPendingAsync() => throw new NotSupportedException();
    }

    private sealed class SignedIn(IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder)
        : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
    {
        protected override Task<AuthenticateResult> HandleAuthenticateAsync()
        {
            var identity = new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "id-1")], "Test");
            return Task.FromResult(AuthenticateResult.Success(new(new ClaimsPrincipal(identity), "Test")));
        }
    }
}
