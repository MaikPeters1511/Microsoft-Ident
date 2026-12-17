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

public class AdminAccessTests
{
    private static WebApplicationFactory<Program> Factory(bool signedIn, bool administrator, SignInMethod method,
        TimeSpan age) =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.AddSingleton<ISessionService>(new FixedSession(method, age));
            services.AddSingleton<IAdministrationStore>(new FixedRole(administrator));
            if (!signedIn) return;
            services.AddAuthentication().AddScheme<AuthenticationSchemeOptions, SignedIn>("Test", null);
            services.PostConfigure<AuthenticationOptions>(o =>
                o.DefaultScheme = o.DefaultAuthenticateScheme = o.DefaultChallengeScheme = o.DefaultForbidScheme = "Test");
        }));

    private static async Task<(HttpStatusCode Status, string Body)> SendAsync(
        WebApplicationFactory<Program> factory, string method, string path)
    {
        using var client = factory.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        var tokenResponse = await client.GetAsync("/api/auth/antiforgery");
        var token = Uri.UnescapeDataString(tokenResponse.Headers.GetValues("Set-Cookie")
            .Single(c => c.StartsWith("XSRF-TOKEN=", StringComparison.Ordinal)).Split(';')[0]["XSRF-TOKEN=".Length..]);
        using var request = new HttpRequestMessage(new HttpMethod(method), path);
        if (method != "GET")
            request.Content = new StringContent("{}", System.Text.Encoding.UTF8, "application/json");
        request.Headers.Add("X-XSRF-TOKEN", token);
        var response = await client.SendAsync(request);
        return (response.StatusCode, await response.Content.ReadAsStringAsync());
    }

    private const string Base = "/api/admin/users";

    public static IEnumerable<Func<(string, string)>> AllRoutes() =>
    [
        () => ("POST", $"{Base}/search"), () => ("GET", $"{Base}/abc"),
        () => ("PUT", $"{Base}/abc/administrator"), () => ("DELETE", $"{Base}/abc/administrator"),
        () => ("POST", $"{Base}/abc/block"), () => ("POST", $"{Base}/abc/unblock"),
        () => ("POST", $"{Base}/abc/reset-two-factor"), () => ("POST", $"{Base}/abc/resend-confirmation"),
    ];

    [Test]
    [MethodDataSource(nameof(AllRoutes))]
    public async Task WithoutSession_IsUnauthorized(string method, string path)
    {
        await using var factory = Factory(signedIn: false, true, SignInMethod.Passkey, TimeSpan.Zero);

        await Assert.That((await SendAsync(factory, method, path)).Status).IsEqualTo(HttpStatusCode.Unauthorized);
    }

    [Test]
    [MethodDataSource(nameof(AllRoutes))]
    public async Task WithoutRole_IsForbidden_WithoutAnyContent(string method, string path)
    {
        await using var factory = Factory(true, administrator: false, SignInMethod.Passkey, TimeSpan.Zero);

        var (status, body) = await SendAsync(factory, method, path);

        await Assert.That(status).IsEqualTo(HttpStatusCode.Forbidden);
        await Assert.That(body).IsEmpty();
    }

    [Test]
    [MethodDataSource(nameof(AllRoutes))]
    public async Task AdministratorWithPasswordOnly_IsToldToSignInStrongly(string method, string path)
    {
        await using var factory = Factory(true, true, SignInMethod.Password, TimeSpan.Zero);

        var (status, body) = await SendAsync(factory, method, path);

        await Assert.That(status).IsEqualTo(HttpStatusCode.Forbidden);
        await Assert.That(body).Contains("admin.strong_authentication_required");
    }

    [Test]
    [Arguments("PUT", "/abc/administrator")]
    [Arguments("DELETE", "/abc/administrator")]
    [Arguments("POST", "/abc/block")]
    [Arguments("POST", "/abc/unblock")]
    [Arguments("POST", "/abc/reset-two-factor")]
    public async Task AdminAction_WithOldSignIn_RequiresReauthentication(string method, string path)
    {
        await using var factory = Factory(true, true, SignInMethod.Passkey, TimeSpan.FromSeconds(301));

        var (status, body) = await SendAsync(factory, method, Base + path);

        await Assert.That(status).IsEqualTo(HttpStatusCode.Forbidden);
        await Assert.That(body).Contains("auth.reauthentication_required");
    }

    // Kein Endpoint unter /api/admin darf nur mit "angemeldet" geschützt sein.
    [Test]
    public async Task EveryAdminEndpoint_CarriesTheAdminPolicy()
    {
        await using var factory = Factory(false, false, SignInMethod.Password, TimeSpan.Zero);
        using var client = factory.CreateClient();

        var endpoints = factory.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>()
            .Where(e => e.RoutePattern.RawText!.TrimStart('/').StartsWith("api/admin", StringComparison.Ordinal))
            .ToList();

        await Assert.That(endpoints.Count).IsEqualTo(8);
        await Assert.That(endpoints.All(e => e.Metadata.GetOrderedMetadata<IAuthorizeData>()
            .Any(a => a.Policy == "AdministratorWithStrongSignIn"))).IsTrue();
    }

    private sealed class FixedSession(SignInMethod method, TimeSpan age) : ISessionService
    {
        public Task<SessionInfo?> CurrentAsync() =>
            Task.FromResult<SessionInfo?>(new(method, DateTimeOffset.UtcNow - age));

        public Task<bool> StartAsync(string accountId, SignInMethod signInMethod, string stamp) => throw new NotSupportedException();
        public Task RefreshAsync(string accountId) => throw new NotSupportedException();
        public Task EndAsync() => throw new NotSupportedException();
        public Task<bool> IsStillValidAsync() => Task.FromResult(true);
        public Task StartPendingSecondFactorAsync(string accountId, string stamp) => throw new NotSupportedException();
        public Task<PendingSignIn?> PendingAsync() => throw new NotSupportedException();
        public Task EndPendingAsync() => throw new NotSupportedException();
    }

    private sealed class FixedRole(bool administrator) : IAdministrationStore
    {
        public Task<bool> IsActiveAdministratorAsync(string accountId) => Task.FromResult(administrator);
        public Task<AccountPage> SearchAsync(string search, int page, int pageSize) => throw new NotSupportedException();
        public Task<AccountDetails?> FindAsync(string accountId) => throw new NotSupportedException();
        public Task<bool> HasAdministratorAsync() => throw new NotSupportedException();
        public Task<bool> OtherActiveAdministratorExistsAsync(string excludingAccountId) => throw new NotSupportedException();
        public Task<T> ExclusiveAsync<T>(string? targetId, Func<Task<T>> action) => throw new NotSupportedException();
        public Task GrantAdministratorAsync(string accountId) => throw new NotSupportedException();
        public Task RevokeAdministratorAsync(string accountId) => throw new NotSupportedException();
        public Task BlockAsync(string accountId) => throw new NotSupportedException();
        public Task UnblockAsync(string accountId) => throw new NotSupportedException();
        public Task RecordAsync(string? actorId, string targetId, AdminAction action) => throw new NotSupportedException();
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
