using System.Net;
using System.Text.RegularExpressions;

namespace App.Deployment.Tests;

[NotInParallel]
public partial class HeaderTests
{
    [GeneratedRegex("'nonce-([0-9a-f]{32})'")]
    private static partial Regex Nonce();

    private static string[] Values(HttpResponseMessage response, string name) =>
        response.Headers.TryGetValues(name, out var values) || response.Content.Headers.TryGetValues(name, out values)
            ? [.. values] : [];

    private static string PagePolicy(string nonce) =>
        $"default-src 'none'; script-src 'self'; style-src 'self' 'nonce-{nonce}'; img-src 'self' data:; "
        + "font-src 'self'; connect-src 'self'; base-uri 'self'; form-action 'self'; frame-ancestors 'none'; object-src 'none'";

    private static async Task AssertProtectedAsync(HttpResponseMessage response)
    {
        await Assert.That(Values(response, "Strict-Transport-Security")).IsEquivalentTo(["max-age=31536000"]);
        await Assert.That(Values(response, "X-Content-Type-Options")).IsEquivalentTo(["nosniff"]);
        await Assert.That(Values(response, "Referrer-Policy")).IsEquivalentTo(["no-referrer"]);
        await Assert.That(Values(response, "Content-Security-Policy").Length).IsEqualTo(1);
    }

    [Test]
    public async Task EveryResponse_CarriesTheProtectionOnce()
    {
        var stack = await Stack.GetAsync();
        using var visitor = new Visitor(stack);
        var html = await (await visitor.GetAsync("/")).Content.ReadAsStringAsync();
        var script = Regex.Match(html, "src=\"(main-[^\"]+\\.js)\"").Groups[1].Value;

        foreach (var path in new[] { "/", "/login", "/index.html", "/" + script, "/theme-init.js", "/i18n/de.json", "/fehlt.js" })
        {
            var response = await visitor.GetAsync(path);
            await AssertProtectedAsync(response);
            await Assert.That(Values(response, "Content-Security-Policy")[0]).StartsWith("default-src 'none'; script-src 'self';");
            await Assert.That(Values(response, "Content-Security-Policy")[0]).DoesNotContain("unsafe-");
        }
        foreach (var path in new[] { "/api/auth/antiforgery", "/api/auth/me" })
        {
            var response = await visitor.GetAsync(path);
            await AssertProtectedAsync(response);
            await Assert.That(Values(response, "Content-Security-Policy")[0])
                .IsEqualTo("default-src 'none'; frame-ancestors 'none'");
            await Assert.That(string.Join(",", Values(response, "Cache-Control"))).Contains("no-store");
            await Assert.That(Values(response, "Cache-Control").Length).IsEqualTo(1);
        }
        // Fehler, den der Eingang selbst erzeugt.
        var tooLarge = await visitor.PostOnceAsync("/api/auth/forgot-password", new { email = new string('a', 70_000) });
        await Assert.That(tooLarge.StatusCode).IsEqualTo(HttpStatusCode.RequestEntityTooLarge);
        await AssertProtectedAsync(tooLarge);
        var file = await visitor.GetAsync("/" + script);
        await Assert.That(string.Join(",", Values(file, "Cache-Control"))).Contains("immutable");
    }

    [Test]
    public async Task EveryPage_GetsItsOwnNonce()
    {
        var stack = await Stack.GetAsync();
        using var visitor = new Visitor(stack);
        var seen = new List<string>();
        foreach (var path in new[] { "/", "/", "/profile" })
        {
            var response = await visitor.GetAsync(path);
            var body = await response.Content.ReadAsStringAsync();
            var policy = Values(response, "Content-Security-Policy")[0];
            var nonce = Nonce().Match(policy).Groups[1].Value;
            seen.Add(nonce);
            await Assert.That(policy).IsEqualTo(PagePolicy(nonce));
            await Assert.That(body).Contains($"<app-root ngCspNonce=\"{nonce}\">");
            // Ein zwischengespeicherter Inhalt hätte eine fremde Nonce.
            await Assert.That(string.Join(",", Values(response, "Cache-Control"))).IsEqualTo("no-store");
            await Assert.That(Values(response, "ETag")).IsEmpty();
            await Assert.That(Values(response, "Last-Modified")).IsEmpty();
            await Assert.That(body).DoesNotContain("<script>").And.DoesNotContain("onload=");
        }
        await Assert.That(seen.Distinct().Count()).IsEqualTo(3);
    }
}
