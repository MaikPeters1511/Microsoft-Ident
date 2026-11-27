using App.Specs.Support;
using Deque.AxeCore.Commons;
using Deque.AxeCore.Playwright;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace App.E2E;

public class AccessibilityTests
{
    private static readonly AxeRunOptions Wcag = new()
    {
        RunOnly = new() { Type = "tag", Values = ["wcag2a", "wcag2aa", "wcag21a", "wcag21aa", "wcag22aa"] },
    };

    /// <summary>Befunde der aktuellen Ansicht: automatische Regeln und Umbruch bei 320 Pixeln (WCAG 1.4.10).</summary>
    internal static async Task CheckAsync(IPage page, string view, List<string> findings)
    {
        // Während eines Farbübergangs (etwa unter dem Mauszeiger) misst axe Zwischenfarben, die niemand lesen muss.
        await page.WaitForFunctionAsync("() => document.getAnimations().every(a => a.playState !== 'running')");
        var result = await page.RunAxe(Wcag);
        findings.AddRange(result.Violations.SelectMany(v =>
            v.Nodes.Select(n => $"{view}: {v.Id} {n.Target} – {v.Help}. {string.Join(' ', (n.Any ?? []).Select(c => c.Message))}")));

        await page.SetViewportSizeAsync(320, 640);
        var width = await page.EvaluateAsync<int>("() => document.documentElement.scrollWidth");
        if (width > 320) findings.Add($"{view}: reflow, {width}px breit");
        await page.SetViewportSizeAsync(1280, 800);
    }

    private static async Task OpenAsync(IPage page, string path)
    {
        await page.GotoAsync(path);
        await Expect(page.GetByRole(AriaRole.Heading, new() { Level = 1 })).ToBeVisibleAsync();
    }

    [Test]
    [Arguments(ColorScheme.Light)]
    [Arguments(ColorScheme.Dark)]
    public async Task AnonymousPages_HaveNoViolations(ColorScheme scheme)
    {
        await using var session = await Browsers.NewSessionAsync(scheme);
        var page = session.Page;
        var findings = new List<string>();

        foreach (var path in new[] { "/login", "/register", "/forgot-password",
            "/reset-password?accountId=x&token=y", "/confirm-email?accountId=x&token=y" })
        {
            await OpenAsync(page, path);
            await CheckAsync(page, $"{scheme} {path}", findings);
        }
        // Zustand mit Fehlermeldungen.
        await OpenAsync(page, "/register");
        await page.Button("Registrieren").ClickAsync();
        await CheckAsync(page, $"{scheme} /register mit Fehlern", findings);

        await Assert.That(string.Join("\n", findings)).IsEqualTo("");
    }

    [Test]
    [Arguments(ColorScheme.Light)]
    [Arguments(ColorScheme.Dark)]
    public async Task ProfileViews_HaveNoViolations(ColorScheme scheme)
    {
        var address = await Ui.NewConfirmedAccountAsync();
        await using var session = await Browsers.NewSessionAsync(scheme);
        var page = session.Page;
        var findings = new List<string>();
        await page.SignInAsync(address);
        await Expect(page.Button("2FA einrichten")).ToBeVisibleAsync();
        await CheckAsync(page, $"{scheme} Profil", findings);

        await page.Button("2FA einrichten").ClickAsync();
        await Expect(page.Field("App-Code")).ToBeVisibleAsync();
        await CheckAsync(page, $"{scheme} 2FA-Einrichtung", findings);
        var key = (await page.TwoFactorSection().Locator("p code").InnerTextAsync()).Trim();
        await page.Field("App-Code").FillAsync(Totp.Code(key));
        await page.Button("Aktivieren").ClickAsync();
        await CheckAsync(page, $"{scheme} Wiederherstellungscodes", findings);
        await page.Button("Ich habe die Codes gespeichert").ClickAsync();
        await page.Button("2FA deaktivieren").ClickAsync();
        await CheckAsync(page, $"{scheme} Dialog", findings);

        await Assert.That(string.Join("\n", findings)).IsEqualTo("");
    }

    [Test]
    [Arguments(ColorScheme.Light)]
    [Arguments(ColorScheme.Dark)]
    public async Task AdminViews_HaveNoViolations(ColorScheme scheme)
    {
        var address = await Ui.NewConfirmedAccountAsync();
        await using var session = await StrongAdmin.NewSessionAsync(scheme);
        var page = session.Page;
        var findings = new List<string>();

        await OpenAsync(page, "/admin/users");
        await Expect(page.GetByRole(AriaRole.Table)).ToBeVisibleAsync();
        await CheckAsync(page, $"{scheme} Kontoliste", findings);
        await page.Field("Suche nach E-Mail oder Anzeigename").FillAsync(address);
        await page.Button("Suchen").ClickAsync();
        await page.GetByRole(AriaRole.Link, new() { Name = address }).ClickAsync();
        await Expect(page.Button("Konto sperren")).ToBeVisibleAsync();
        await CheckAsync(page, $"{scheme} Kontodetail", findings);
        await page.Button("Konto sperren").ClickAsync();
        await CheckAsync(page, $"{scheme} Admin-Dialog", findings);

        // Die Kennzeichen "Gesperrt" und "Unbestätigt" haben eigene Farben.
        await page.GetByRole(AriaRole.Dialog).GetByRole(AriaRole.Button, new() { Name = "Konto sperren" }).ClickAsync();
        await Expect(page.Button("Konto entsperren")).ToBeVisibleAsync();
        await CheckAsync(page, $"{scheme} gesperrtes Konto", findings);
        var unconfirmed = AccountFixture.NewAddress();
        using (var api = new ApiClient()) await AccountFixture.CreateUnconfirmedAsync(api, unconfirmed);
        foreach (var (account, badge) in new[] { (address, "Gesperrt"), (unconfirmed, "Unbestätigt") })
        {
            await OpenAsync(page, "/admin/users");
            await page.Field("Suche nach E-Mail oder Anzeigename").FillAsync(account);
            await page.Button("Suchen").ClickAsync();
            await Expect(page.Locator("tbody .badge").GetByText(badge, new() { Exact = true }).First).ToBeVisibleAsync();
            await CheckAsync(page, $"{scheme} Liste: {badge}", findings);
        }

        await Assert.That(string.Join("\n", findings)).IsEqualTo("");
    }
}
