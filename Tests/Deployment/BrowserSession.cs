using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Microsoft.Playwright;

namespace App.Deployment.Tests;

/// <summary>
/// Chrome vertraut genau dem öffentlichen Schlüssel des Testzertifikats. Jede andere Zertifikatsprüfung bleibt.
/// </summary>
public sealed class BrowserSession(IPlaywright playwright, IBrowser browser, IBrowserContext context, IPage page)
    : IAsyncDisposable
{
    private const string Collect =
        "window.__csp=[];document.addEventListener('securitypolicyviolation',"
        + "e=>window.__csp.push(e.violatedDirective+' '+(e.blockedURI||'inline')+' @ '+location.pathname))";

    public IPage Page => page;
    public IBrowserContext Context => context;
    public List<string> Violations { get; } = [];

    public static async Task<BrowserSession> StartAsync(Stack stack)
    {
        using var certificate = X509Certificate2.CreateFromPem(stack.WebCertificate);
        var pin = Convert.ToBase64String(SHA256.HashData(certificate.PublicKey.ExportSubjectPublicKeyInfo()));
        var playwright = await Playwright.CreateAsync();
        var browser = await playwright.Chromium.LaunchAsync(new()
        {
            Channel = Environment.GetEnvironmentVariable("E2E_BROWSER_CHANNEL") ?? "chrome",
            Args = [$"--host-resolver-rules=MAP {Stack.Host} 127.0.0.1", $"--ignore-certificate-errors-spki-list={pin}"],
        });
        var context = await browser.NewContextAsync(new() { BaseURL = stack.PublicUrl, Locale = "de-DE" });
        await context.AddInitScriptAsync(Collect);
        var page = await context.NewPageAsync();
        var session = new BrowserSession(playwright, browser, context, page);
        page.Console += (_, message) =>
        {
            if (message.Text.Contains("Content Security Policy", StringComparison.Ordinal))
                session.Violations.Add("Konsole: " + message.Text);
        };
        return session;
    }

    /// <summary>Nach jeder Ansicht: Verstöße sammeln und prüfen, dass alle Stile wirken.</summary>
    public async Task CheckAsync(string view)
    {
        await page.WaitForTimeoutAsync(300);
        Violations.AddRange((await page.EvaluateAsync<string[]>("window.__csp.splice(0)")).Select(v => $"{view}: {v}"));
        var styled = await page.EvaluateAsync<bool>(
            "() => [...document.querySelectorAll('style')].every(s => s.nonce && s.sheet) "
            + "&& [...document.querySelectorAll('link[rel=stylesheet]')].every(l => l.sheet && l.media !== 'print') "
            + "&& getComputedStyle(document.querySelector('.app-header')).borderImageSource.includes('gradient')");
        if (!styled) Violations.Add($"{view}: Stile fehlen");
    }

    public async ValueTask DisposeAsync()
    {
        await browser.CloseAsync();
        playwright.Dispose();
    }

    internal static ILocator Button(IPage page, string name) =>
        page.GetByRole(AriaRole.Button, new() { Name = name, Exact = true });

    internal static ILocator Field(IPage page, string label) => page.GetByLabel(label, new() { Exact = true });

    internal static async Task SignInAsync(IPage page, string address)
    {
        await page.GotoAsync("/login");
        await Field(page, "E-Mail-Adresse").FillAsync(address);
        await Field(page, "Passwort").FillAsync(Visitor.Password);
        await Button(page, "Anmelden").ClickAsync();
    }

    internal static async Task AddVirtualAuthenticatorAsync(BrowserSession session)
    {
        var devtools = await session.Context.NewCDPSessionAsync(session.Page);
        await devtools.SendAsync("WebAuthn.enable");
        await devtools.SendAsync("WebAuthn.addVirtualAuthenticator", new Dictionary<string, object>
        {
            ["options"] = new Dictionary<string, object>
            {
                ["protocol"] = "ctap2", ["transport"] = "internal", ["hasResidentKey"] = true,
                ["hasUserVerification"] = true, ["isUserVerified"] = true, ["automaticPresenceSimulation"] = true,
            },
        });
    }
}
