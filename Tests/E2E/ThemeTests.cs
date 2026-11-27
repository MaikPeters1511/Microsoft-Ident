using App.Domain.Accounts;
using App.Specs.Support;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace App.E2E;

public class ThemeTests
{
    private static ILocator Theme(IPage page, string code) => page.Locator($"input[name=colorTheme][value={code}]");

    private static Task<string> RootAsync(IPage page, string attribute) =>
        page.EvaluateAsync<string>($"() => document.documentElement.getAttribute('{attribute}') ?? ''");

    private static Task<string> ButtonLookAsync(IPage page) => page.Button("Speichern")
        .EvaluateAsync<string>("e => getComputedStyle(e).backgroundImage + ' ' + getComputedStyle(e).borderRadius");

    // Jeder Test mit eigenem Konto: Die Wahl wird dort gespeichert.
    private static async Task<UiSession> SettingsAsync()
    {
        var address = await Ui.NewConfirmedAccountAsync();
        var session = await Browsers.NewSessionAsync();
        await session.DisableConditionalUiAsync();
        await session.Page.SignInAsync(address);
        await session.Page.GotoAsync("/settings");
        await Expect(Theme(session.Page, "aurora")).ToBeCheckedAsync();
        return session;
    }

    [Test]
    public async Task ChosenTheme_AppliesAtOnce_AndSurvivesReload()
    {
        await using var session = await SettingsAsync();
        var page = session.Page;
        await page.GotoAsync("/profile");
        await Expect(page.Button("Speichern")).ToBeVisibleAsync();
        var before = await ButtonLookAsync(page);
        await page.GetByRole(AriaRole.Link, new() { Name = "Einstellungen" }).ClickAsync();

        // Erst nach der Antwort neu laden, sonst gilt noch die alte Wahl aus dem Konto.
        await page.RunAndWaitForResponseAsync(
            () => Theme(page, "forest").CheckAsync(), r => r.Url.EndsWith("/api/profile/preferences"));

        await Assert.That(await RootAsync(page, "data-theme")).IsEqualTo("forest");
        await page.GetByRole(AriaRole.Link, new() { Name = "Profil" }).ClickAsync();
        await Expect(page.Button("Speichern")).ToBeVisibleAsync();
        var chosen = await ButtonLookAsync(page);
        await Assert.That(chosen).IsNotEqualTo(before);
        await page.ReloadAsync();
        await Expect(page.Button("Speichern")).ToBeVisibleAsync();
        await Assert.That(await RootAsync(page, "data-theme")).IsEqualTo("forest");
        await Assert.That(await ButtonLookAsync(page)).IsEqualTo(chosen);
    }

    [Test]
    public async Task Settings_RequireSignIn()
    {
        var address = await Ui.NewConfirmedAccountAsync();
        await using var session = await Browsers.NewSessionAsync();
        await session.DisableConditionalUiAsync();
        var page = session.Page;
        var link = page.GetByRole(AriaRole.Link, new() { Name = "Einstellungen" });

        await page.GotoAsync("/settings");

        await page.ExpectPathAsync("/login");
        await Expect(page.Button("Anmelden")).ToBeVisibleAsync();
        await Expect(page.Locator("input[name=colorTheme]")).ToHaveCountAsync(0);
        await Expect(link).ToHaveCountAsync(0);
        await page.FillSignInAsync(address);
        await page.ExpectPathAsync("/settings");
        await Expect(Theme(page, "aurora")).ToBeCheckedAsync();
        await Expect(link).ToBeVisibleAsync();
    }

    [Test]
    public async Task ThemeAndAppearance_AreIndependent()
    {
        await using var session = await SettingsAsync();
        var page = session.Page;
        await page.Locator("input[name=appearance][value=dark]").CheckAsync();

        await Theme(page, "berry").CheckAsync();

        await Assert.That(await RootAsync(page, "data-bs-theme")).IsEqualTo("dark");
        await Assert.That(await RootAsync(page, "data-theme")).IsEqualTo("berry");
        await Expect(page.Locator("input[name=appearance][value=dark]")).ToBeCheckedAsync();
    }

    [Test]
    public async Task Theme_CanBeChosen_ByKeyboardOnly()
    {
        await using var session = await SettingsAsync();
        var page = session.Page;

        // Mit Tab bis zur Gruppe; innerhalb der Gruppe wählen die Pfeiltasten.
        var reached = false;
        for (var i = 0; i < 20 && !reached; i++)
        {
            await page.Keyboard.PressAsync("Tab");
            reached = await page.EvaluateAsync<bool>("() => document.activeElement?.name === 'colorTheme'");
        }
        await Assert.That(reached).IsTrue();
        await page.Keyboard.PressAsync("ArrowRight");

        await Expect(Theme(page, "slate")).ToBeCheckedAsync();
        await Assert.That(await RootAsync(page, "data-theme")).IsEqualTo("slate");
    }

    // Die Linie ist die einzige Trennung unter der Kopfzeile; Schwarz auf Schwarz verschwindet sie.
    [Test]
    public async Task ContrastTheme_KeepsTheAccentLineVisible_InDarkMode()
    {
        await using var session = await SettingsAsync();
        var page = session.Page;
        await page.Locator("input[name=appearance][value=dark]").CheckAsync();

        await Theme(page, "contrast").CheckAsync();

        var light = "rgb(245, 245, 245)";
        foreach (var line in new[] { (".app-header", "borderImageSource"), (".preview-bar", "backgroundImage") })
        {
            var selector = line.Item1 == ".preview-bar" ? ".theme-preview[data-theme=contrast] .preview-bar" : line.Item1;
            var image = await page.Locator(selector).EvaluateAsync<string>($"e => getComputedStyle(e).{line.Item2}");
            await Assert.That(image).Contains(light);
        }
    }

    /// <summary>
    /// Alle Themes auf denselben geladenen Ansichten. Das Attribut wird direkt gesetzt: So speichert kein Durchlauf
    /// das Theme in einem Konto, das auch andere Tests benutzen.
    /// </summary>
    private static async Task CheckAllThemesAsync(IPage page, ColorScheme scheme, string view, List<string> findings)
    {
        foreach (var code in Enum.GetValues<ColorTheme>().Select(t => t.Code()))
        {
            await page.EvaluateAsync("code => document.documentElement.setAttribute('data-theme', code)", code);
            await AccessibilityTests.CheckAsync(page, $"{code} {scheme} {view}", findings);
        }
    }

    [Test]
    [Arguments(ColorScheme.Light)]
    [Arguments(ColorScheme.Dark)]
    public async Task EveryTheme_IsReadable(ColorScheme scheme)
    {
        var address = await Ui.NewConfirmedAccountAsync();
        var findings = new List<string>();
        await using (var session = await Browsers.NewSessionAsync(scheme))
        {
            var page = session.Page;
            await page.EmulateMediaAsync(new() { ColorScheme = scheme, ReducedMotion = ReducedMotion.Reduce });
            await session.DisableConditionalUiAsync();
            await session.AddAuthenticatorAsync();
            await page.GotoAsync("/register");
            await Expect(page.Button("Registrieren")).ToBeVisibleAsync();
            await CheckAllThemesAsync(page, scheme, "Registrierung", findings);
            await page.GotoAsync("/login");
            await page.Field("E-Mail-Adresse").FillAsync(address);
            await page.Field("Passwort").FillAsync("falsches-passwort");
            await page.Button("Anmelden").ClickAsync();
            await Expect(page.GetByRole(AriaRole.Alert)).ToBeVisibleAsync();
            await page.Mouse.MoveAsync(0, 0);
            await CheckAllThemesAsync(page, scheme, "Anmeldung mit Fehler", findings);

            await page.SignInAsync(address);
            await page.Button("Passkey hinzufügen").ClickAsync();
            await Expect(page.GetByText("Passkey 1").First).ToBeVisibleAsync();
            await page.Mouse.MoveAsync(0, 0);
            await CheckAllThemesAsync(page, scheme, "Profil", findings);

            await page.GetByRole(AriaRole.Link, new() { Name = "Einstellungen" }).ClickAsync();
            await Expect(Theme(page, "aurora")).ToBeVisibleAsync();
            await page.Mouse.MoveAsync(0, 0);
            await CheckAllThemesAsync(page, scheme, "Einstellungen", findings);
        }
        await using (var admin = await StrongAdmin.NewSessionAsync(scheme))
        {
            var page = admin.Page;
            await page.EmulateMediaAsync(new() { ColorScheme = scheme, ReducedMotion = ReducedMotion.Reduce });
            await page.GotoAsync("/admin/users");
            await Expect(page.GetByRole(AriaRole.Table)).ToBeVisibleAsync();
            await CheckAllThemesAsync(page, scheme, "Kontoliste", findings);
        }

        await Assert.That(string.Join("\n", findings)).IsEqualTo("");
    }
}
