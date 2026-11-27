using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using App.Specs.Support;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace App.Deployment.Tests;

[NotInParallel]
public class BrowserTests
{
    private const string Collect =
        "window.__csp=[];document.addEventListener('securitypolicyviolation',"
        + "e=>window.__csp.push(e.violatedDirective+' '+(e.blockedURI||'inline')+' @ '+location.pathname))";

    /// <summary>
    /// Chrome vertraut genau dem öffentlichen Schlüssel des Testzertifikats. Jede andere Zertifikatsprüfung bleibt.
    /// </summary>
    private sealed class Session(IPlaywright playwright, IBrowser browser, IBrowserContext context, IPage page)
        : IAsyncDisposable
    {
        public IPage Page => page;
        public IBrowserContext Context => context;
        public List<string> Violations { get; } = [];

        public static async Task<Session> StartAsync(Stack stack)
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
            var session = new Session(playwright, browser, context, page);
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
    }

    private static ILocator Button(IPage page, string name) =>
        page.GetByRole(AriaRole.Button, new() { Name = name, Exact = true });

    private static ILocator Field(IPage page, string label) => page.GetByLabel(label, new() { Exact = true });

    private static async Task SignInAsync(IPage page, string address)
    {
        await page.GotoAsync("/login");
        await Field(page, "E-Mail-Adresse").FillAsync(address);
        await Field(page, "Passwort").FillAsync(Visitor.Password);
        await Button(page, "Anmelden").ClickAsync();
    }

    private static async Task AddVirtualAuthenticatorAsync(Session session)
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

    [Test]
    public async Task Interface_WorksUnderThePolicy()
    {
        var stack = await Stack.GetAsync();
        var admin = await AdminAccount.GetAsync();
        var address = Visitor.NewAddress();
        using (var visitor = new Visitor(stack)) await visitor.CreateAccountAsync(address);
        await stack.RecreateApiAsync(); // frisches Kontingent
        await using (var session = await Session.StartAsync(stack))
        {
            var page = session.Page;
            await AddVirtualAuthenticatorAsync(session);
            // Ohne Conditional UI: Die Anmeldung mit Passkey beginnt erst mit dem Button.
            await session.Context.AddInitScriptAsync(
                "if (window.PublicKeyCredential) PublicKeyCredential.isConditionalMediationAvailable = async () => false;");
            foreach (var path in new[] { "/register", "/forgot-password", "/reset-password?accountId=x&token=y",
                "/confirm-email?accountId=x&token=y", "/login" })
            {
                await page.GotoAsync(path);
                await Expect(page.GetByRole(AriaRole.Heading, new() { Level = 1 })).ToBeVisibleAsync();
                await session.CheckAsync(path);
            }
            await Expect(page.Locator("app-aurora-background")).ToHaveAttributeAsync("data-state", "moving");
            await Field(page, "Sprache").SelectOptionAsync("en");
            await Expect(page.GetByRole(AriaRole.Heading, new() { Name = "Sign in" })).ToBeVisibleAsync();
            await session.CheckAsync("/login en");
            await Field(page, "Language").SelectOptionAsync("de");

            await SignInAsync(page, address);
            await Expect(Button(page, "2FA einrichten")).ToBeVisibleAsync();
            await session.CheckAsync("Profil");
            await Button(page, "Passkey hinzufügen").ClickAsync();
            await Expect(page.GetByText("Passkey 1").First).ToBeVisibleAsync();
            await session.CheckAsync("Passkey angelegt");
            await Button(page, "2FA einrichten").ClickAsync();
            await Expect(page.Locator("app-qr-code svg")).ToBeVisibleAsync();
            await session.CheckAsync("2FA mit QR-Code");

            await page.GotoAsync("/settings");
            foreach (var theme in new[] { "slate", "forest", "sunset", "berry", "contrast", "aurora" })
            {
                await page.RunAndWaitForResponseAsync(
                    () => page.Locator($"input[name=colorTheme][value={theme}]").CheckAsync(),
                    r => r.Url.EndsWith("/api/profile/preferences", StringComparison.Ordinal));
                await session.CheckAsync($"Einstellungen {theme}");
            }
            await Button(page, "Abmelden").ClickAsync();
            await Button(page, "Mit Passkey anmelden").ClickAsync();
            await Expect(Button(page, "Abmelden")).ToBeVisibleAsync();
            await session.CheckAsync("Anmeldung mit Passkey");

            await Assert.That(string.Join("\n", session.Violations)).IsEqualTo("");
        }
        await using (var session = await Session.StartAsync(stack))
        {
            var page = session.Page;
            await SignInAsync(page, AdminAccount.Address);
            await Field(page, "App-Code").FillAsync(await admin.NextCodeAsync());
            await Button(page, "Bestätigen").ClickAsync();
            await page.GetByRole(AriaRole.Link, new() { Name = "Administration" }).ClickAsync();
            await Expect(page.GetByRole(AriaRole.Table)).ToBeVisibleAsync();
            await session.CheckAsync("Kontoliste");
            await Field(page, "Suche nach E-Mail oder Anzeigename").FillAsync(address);
            await Button(page, "Suchen").ClickAsync();
            await page.GetByRole(AriaRole.Link, new() { Name = address }).ClickAsync();
            await Button(page, "Konto sperren").ClickAsync();
            await Expect(page.GetByRole(AriaRole.Dialog)).ToBeVisibleAsync();
            await session.CheckAsync("Rückfrage");

            await Assert.That(string.Join("\n", session.Violations)).IsEqualTo("");
        }
    }

    [Test]
    public async Task InjectedScript_DoesNotRun()
    {
        var stack = await Stack.GetAsync();
        await using var session = await Session.StartAsync(stack);
        var page = session.Page;
        await page.GotoAsync("/login");
        await Expect(Button(page, "Anmelden")).ToBeVisibleAsync();

        await page.EvaluateAsync(
            "() => { const s = document.createElement('script'); s.textContent = 'window.__injected = true'; document.body.append(s); }");
        await page.WaitForTimeoutAsync(300);

        await Assert.That(await page.EvaluateAsync<bool>("() => window.__injected === true")).IsFalse();
        await Assert.That(await page.EvaluateAsync<string[]>("window.__csp"))
            .Contains(v => v.StartsWith("script-src", StringComparison.Ordinal));
    }

    /// <summary>
    /// Eine fremde Seite im selben Netz, wirklich ausgeliefert. Eine von Playwright nachgestellte Seite gälte als
    /// öffentlich: Chrome ließe sie gar nicht auf lokale Adressen zu, und der Test bliebe auch ohne Schutz grün.
    /// </summary>
    private static (HttpListener Server, string Address) ForeignSite(string html)
    {
        using var probe = new TcpListener(IPAddress.Loopback, 0);
        probe.Start();
        var address = $"http://127.0.0.1:{((IPEndPoint)probe.LocalEndpoint).Port}/";
        probe.Stop();
        var server = new HttpListener { Prefixes = { address } };
        server.Start();
        _ = Task.Run(async () =>
        {
            while (server.IsListening)
            {
                HttpListenerContext request;
                try { request = await server.GetContextAsync(); }
                catch (Exception e) when (e is HttpListenerException or ObjectDisposedException) { return; } // beendet
                request.Response.ContentType = "text/html";
                var body = Encoding.UTF8.GetBytes(html);
                await request.Response.OutputStream.WriteAsync(body);
                request.Response.Close();
            }
        });
        return (server, address);
    }

    [Test]
    public async Task ForeignPage_CannotFrameTheApplication()
    {
        var stack = await Stack.GetAsync();
        await using var session = await Session.StartAsync(stack);
        var page = session.Page;
        var target = $"{stack.PublicUrl}/login";
        var (server, address) = ForeignSite($"<!doctype html><iframe src=\"{target}\"></iframe>");
        using var _ = server;

        // Die Anwendung muss geantwortet haben; erst ihre Antwort darf das Einbetten verhindern.
        var response = await page.RunAndWaitForResponseAsync(() => page.GotoAsync(address), r => r.Url == target);
        await page.WaitForTimeoutAsync(3000);

        await Assert.That(response.Status).IsEqualTo(200);
        await Assert.That(page.Frames.Count).IsGreaterThan(1);
        foreach (var frame in page.Frames.Where(f => f != page.MainFrame))
            await Assert.That(await frame.Locator("app-root").CountAsync()).IsEqualTo(0);
    }
}
