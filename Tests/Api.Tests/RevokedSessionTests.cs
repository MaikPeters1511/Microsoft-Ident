using System.Net;
using System.Security.Claims;
using System.Text.Encodings.Web;
using App.Application.Abstractions;
using App.Domain.Accounts;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace App.Api.Tests;

// Zwischen zwei Prüfungen des Security Stamps wirkt ein widerrufenes Cookie noch angemeldet.
// Ändern darf es dann nichts: Sonst könnte es sich ein neues, gültiges Cookie ausstellen lassen.
public class RevokedSessionTests
{
    [Test]
    public async Task EveryChange_WithARevokedSession_IsUnauthorized()
    {
        var session = new RevokedSession();
        await using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services =>
            {
                services.AddSingleton<ISessionService>(session);
                services.AddAuthentication().AddScheme<AuthenticationSchemeOptions, SignedIn>("Test", null);
                services.PostConfigure<AuthenticationOptions>(o =>
                    o.DefaultScheme = o.DefaultAuthenticateScheme = o.DefaultChallengeScheme = "Test");
            }));
        using var client = factory.CreateClient(new() { BaseAddress = new Uri("https://localhost") });
        var tokenResponse = await client.GetAsync("/api/auth/antiforgery");
        var token = Uri.UnescapeDataString(tokenResponse.Headers.GetValues("Set-Cookie")
            .Single(c => c.StartsWith("XSRF-TOKEN=", StringComparison.Ordinal)).Split(';')[0]["XSRF-TOKEN=".Length..]);

        // Aus den registrierten Endpoints, damit auch jeder künftige erfasst ist.
        var changes = factory.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>()
            .Where(e => e.Metadata.GetMetadata<IAllowAnonymous>() is null)
            .SelectMany(e => (e.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods ?? [])
                .Where(m => m != "GET")
                .Select(m => (Method: m, Path: "/" + e.RoutePattern.RawText!.TrimStart('/').Replace("{id}", "abc"))))
            .ToList();
        var accepted = new List<string>();
        foreach (var (method, path) in changes)
        {
            using var request = new HttpRequestMessage(new HttpMethod(method), path)
            {
                Content = new StringContent("{}", System.Text.Encoding.UTF8, "application/json"),
            };
            request.Headers.Add("X-XSRF-TOKEN", token);
            var status = (await client.SendAsync(request)).StatusCode;
            if (status != HttpStatusCode.Unauthorized) accepted.Add($"{method} {path}: {(int)status}");
        }

        await Assert.That(changes.Count).IsGreaterThan(15);
        await Assert.That(string.Join(" | ", accepted)).IsEqualTo("");
        await Assert.That(session.Ended).IsEqualTo(changes.Count);
    }

    private sealed class RevokedSession : ISessionService
    {
        public int Ended { get; private set; }
        public Task<bool> IsStillValidAsync() => Task.FromResult(false);
        public Task EndAsync() { Ended++; return Task.CompletedTask; }
        public Task<SessionInfo?> CurrentAsync() =>
            Task.FromResult<SessionInfo?>(new(SignInMethod.Passkey, DateTimeOffset.UtcNow));
        public Task<bool> StartAsync(string accountId, SignInMethod method, string stamp) => throw new NotSupportedException();
        public Task RefreshAsync(string accountId) => throw new NotSupportedException();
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
