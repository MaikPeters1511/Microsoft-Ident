using System.Net;

namespace App.Deployment.Tests;

[NotInParallel]
public class LogContentTests
{
    internal static async Task<string> AllLogsAsync(Stack stack)
    {
        await Task.Delay(1000);
        return (await stack.ComposeAsync(["logs", "--no-color", "db", "migrate", "api", "web"])).Output;
    }

    // Wenn zwei Registrierungen derselben Adresse zugleich laufen, scheitert eine an der Datenbank.
    [Test]
    public async Task SimultaneousRegistrations_DoNotNameTheAddress()
    {
        var stack = await Stack.GetAsync();
        var addresses = new List<string>();
        var logs = "";
        for (var round = 0; round < 6 && !logs.Contains("duplicate key"); round++)
        {
            var address = $"doppelt-{Guid.NewGuid():N}@example.test";
            addresses.Add(address);
            var visitors = Enumerable.Range(0, 4).Select(_ => new Visitor(stack)).ToList();
            await Task.WhenAll(visitors.Select(v => v.PostAsync("/api/auth/register",
                new { email = address, password = Visitor.Password, language = "de", theme = "system" })));
            await Task.Delay(4000);
            logs = await AllLogsAsync(stack);
            visitors.ForEach(v => v.Dispose());
        }

        // Ohne den Fall selbst belegt der Test nichts.
        await Assert.That(logs).Contains("duplicate key value violates unique constraint \"UserNameIndex\"");
        foreach (var address in addresses)
            await Assert.That(logs.Contains(address, StringComparison.OrdinalIgnoreCase)).IsFalse();
    }

    // Alle Abläufe mit Geheimnissen, auch gescheitert. Kein Container wird dabei neu erstellt, sonst verschwände sein Protokoll.
    [Test]
    public async Task Flows_LeaveNoSecrets()
    {
        var stack = await Stack.GetAsync();
        var admin = await AdminAccount.GetAsync();
        await BackupKeys.EnsureAsync(stack);
        await stack.StartMailAsync();
        await stack.RecreateApiAsync(); // frisches Kontingent, vor allen Abläufen
        var secrets = new Dictionary<string, string>
        {
            ["Passwort"] = Visitor.Password, ["falsches Passwort"] = $"falsch-{Guid.NewGuid():N}",
            ["neues Passwort"] = $"neu-{Guid.NewGuid():N}", ["Passwort bei Störung"] = $"stoerung-{Guid.NewGuid():N}",
            ["DB-Verwalter"] = stack.DatabasePassword, ["DB-Besitzer"] = stack.OwnerPassword,
            ["DB-API"] = stack.ApiPassword, ["DB-Sicherung"] = stack.BackupPassword,
            ["Mailserver"] = stack.MailPassword, ["Passwort des Sicherungsschlüssels"] = BackupKeys.Passphrase,
        };
        void Add(string name, string value) => secrets[$"{name} {secrets.Count}"] = value;
        var address = Visitor.NewAddress();
        var output = new System.Text.StringBuilder();
        using var visitor = new Visitor(stack);

        await visitor.RegisterAsync(address);
        var (accountId, confirmation) = await stack.Mail.ConfirmationAsync(address);
        Add("Bestätigungstoken", confirmation);
        await visitor.GetAsync($"/confirm-email?accountId={accountId}&token={Uri.EscapeDataString(confirmation)}");
        await visitor.PostAsync("/api/auth/confirm-email", new { accountId, token = confirmation, password = secrets["falsches Passwort"] });
        (await visitor.PostAsync("/api/auth/confirm-email", new { accountId, token = confirmation, password = Visitor.Password })).EnsureSuccessStatusCode();
        await visitor.PostAsync("/api/auth/login", new { email = address, password = secrets["falsches Passwort"] });
        (await visitor.SignInAsync(address)).EnsureSuccessStatusCode();
        foreach (var cookie in visitor.CookieValues()) Add("Cookie", cookie);
        var setup = await Visitor.JsonAsync(await visitor.PostAsync("/api/auth/two-factor/setup", new { }));
        var key = setup.GetProperty("sharedKey").GetString()!;
        Add("2FA-Schlüssel", key);
        var used = App.Specs.Support.Totp.Window();
        var enabled = await Visitor.JsonAsync(await visitor.PostAsync("/api/auth/two-factor/enable",
            new { code = App.Specs.Support.Totp.CodeAt(key, used) }));
        var recovery = enabled.GetProperty("recoveryCodes").EnumerateArray().Select(c => c.GetString()!).ToList();
        recovery.ForEach(code => Add("Wiederherstellungscode", code));
        using (var second = new Visitor(stack))
        {
            (await second.SignInAsync(address)).EnsureSuccessStatusCode();
            await second.PostAsync("/api/auth/login/recovery-code", new { code = "falsch-falsch" });
            (await second.PostAsync("/api/auth/login/recovery-code", new { code = recovery[0] })).EnsureSuccessStatusCode();
            foreach (var cookie in second.CookieValues()) Add("Cookie", cookie);
        }
        (await visitor.PostAsync("/api/auth/two-factor/disable", new { })).EnsureSuccessStatusCode();
        await visitor.PostAsync("/api/auth/change-password",
            new { currentPassword = secrets["falsches Passwort"], newPassword = secrets["neues Passwort"] });
        (await visitor.PostAsync("/api/auth/change-password",
            new { currentPassword = Visitor.Password, newPassword = secrets["neues Passwort"] })).EnsureSuccessStatusCode();
        (await visitor.PostAsync("/api/auth/forgot-password", new { email = address })).EnsureSuccessStatusCode();
        var (_, reset) = await stack.Mail.LinkAsync(address, "/reset-password");
        Add("Reset-Token", reset);
        await visitor.GetAsync($"/reset-password?accountId={accountId}&token={Uri.EscapeDataString(reset)}");
        await visitor.PostAsync("/api/auth/reset-password", new { accountId, token = reset, password = "kurz" });
        (await visitor.PostAsync("/api/auth/reset-password", new { accountId, token = reset, password = Visitor.Password })).EnsureSuccessStatusCode();

        // Passkey im Browser; die gesendeten Antworten des Authenticators sind selbst geheim.
        await using (var browser = await BrowserSession.StartAsync(stack))
        {
            var posted = new List<string>();
            browser.Page.Request += (_, request) =>
            {
                if (request.Method == "POST" && request.Url.Contains("/passkeys/") && request.PostData is { Length: > 100 } body)
                    posted.Add(body);
            };
            await BrowserSession.AddVirtualAuthenticatorAsync(browser);
            await browser.Context.AddInitScriptAsync(
                "if (window.PublicKeyCredential) PublicKeyCredential.isConditionalMediationAvailable = async () => false;");
            await BrowserSession.SignInAsync(browser.Page, address);
            await BrowserSession.Button(browser.Page, "Passkey hinzufügen").ClickAsync();
            await Microsoft.Playwright.Assertions.Expect(browser.Page.GetByText("Passkey 1").First).ToBeVisibleAsync();
            await BrowserSession.Button(browser.Page, "Abmelden").ClickAsync();
            await BrowserSession.Button(browser.Page, "Mit Passkey anmelden").ClickAsync();
            await Microsoft.Playwright.Assertions.Expect(BrowserSession.Button(browser.Page, "Abmelden")).ToBeVisibleAsync();
            foreach (var cookie in await browser.Context.CookiesAsync()) Add("Browser-Cookie", cookie.Value);
            foreach (var body in posted)
                foreach (System.Text.RegularExpressions.Match value in
                    System.Text.RegularExpressions.Regex.Matches(body, "(?:signature|attestationObject|clientDataJSON)[^A-Za-z0-9_-]+([A-Za-z0-9_-]{40,})"))
                    Add("Passkey-Antwort", value.Groups[1].Value);
            await Assert.That(secrets.Keys.Any(k => k.StartsWith("Passkey-Antwort"))).IsTrue();
        }

        // Verwaltung
        using (var administrator = await admin.SignInAsync(stack))
        {
            foreach (var cookie in administrator.CookieValues()) Add("Verwalter-Cookie", cookie);
            var page = await Visitor.JsonAsync(await administrator.PostAsync("/api/admin/users/search", new { search = address, page = 1 }));
            var id = page.GetProperty("items")[0].GetProperty("id").GetString();
            await administrator.PostAsync($"/api/admin/users/{id}/block", new { });
            await administrator.PostAsync($"/api/admin/users/{id}/unblock", new { });
        }

        // Störungen: Mailserver und Datenbank
        await stack.StopMailAsync();
        using var later = new Visitor(stack);
        await later.PostAsync("/api/auth/forgot-password", new { email = address });
        await Task.Delay(15000);
        await stack.RequireAsync("stop", "db");
        await later.PostAsync("/api/auth/login", new { email = address, password = secrets["Passwort bei Störung"] });
        var unsaved = Visitor.NewAddress();
        await later.PostAsync("/api/auth/register",
            new { email = unsaved, password = secrets["Passwort bei Störung"], language = "de", theme = "system" });
        await Task.Delay(5000);
        output.Append((await stack.DeliveryAsync("delivery-check")).Output);
        await stack.RequireAsync("start", "db");
        await stack.UpAsync(); // startet nur, erstellt nichts neu außer dem Mailserver
        await Task.Delay(3000);

        // Ausgaben der Befehle für den Betrieb
        var folder = SharedFolder.Create("app-backups-");
        var environment = new Dictionary<string, string> { ["BACKUP_DIR"] = folder };
        var logDirectory = Directory.CreateTempSubdirectory("app-logs-").FullName;
        environment["LOG_DIR"] = logDirectory;
        foreach (var command in new[] { "backup", "check", "logs", "logs-check" })
            output.Append((await stack.OpsAsync(environment, command)).Output);
        var everything = await AllLogsAsync(stack) + output;

        // Gegenprobe der Suche: Die Abläufe stehen tatsächlich darin.
        foreach (var path in new[] { "/api/auth/reset-password", "/api/auth/change-password", "/api/auth/passkeys/sign-in",
            "/api/auth/login/recovery-code", "\"GET /reset-password HTTP" })
            await Assert.That(everything).Contains(path);
        var found = secrets.Where(s => s.Value.Length >= 8 && everything.Contains(s.Value, StringComparison.Ordinal))
            .Select(s => s.Key);
        await Assert.That(string.Join(", ", found)).IsEqualTo("");
        foreach (var pattern in new[] { "token=", "CfDJ8", "AQAAAA", "otpauth://" })
            await Assert.That(everything.Contains(pattern, StringComparison.Ordinal)).IsFalse();
        foreach (var mail in new[] { address, unsaved })
            await Assert.That(everything.Contains(mail, StringComparison.OrdinalIgnoreCase)).IsFalse();
    }
}
