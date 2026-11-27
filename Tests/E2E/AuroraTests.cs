using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace App.E2E;

public class AuroraTests
{
    // Zählt Zeichenbefehle und merkt sich die Grafikverbindungen; so ist "es wird nicht mehr gezeichnet" prüfbar.
    private const string Probe = """
        window.__draws = 0; window.__gl = [];
        const get = HTMLCanvasElement.prototype.getContext;
        HTMLCanvasElement.prototype.getContext = function (type, ...rest) {
            const context = get.call(this, type, ...rest);
            if (context && type === 'webgl' && !window.__gl.includes(context)) window.__gl.push(context);
            return context;
        };
        const draw = WebGLRenderingContext.prototype.drawArrays;
        WebGLRenderingContext.prototype.drawArrays = function (...args) { window.__draws++; return draw.apply(this, args); };
        """;

    private static ILocator Aurora(IPage page) => page.Locator("app-aurora-background");

    private static Task ExpectStateAsync(IPage page, string state, int timeout = 5000) =>
        Expect(Aurora(page)).ToHaveAttributeAsync("data-state", state, new() { Timeout = timeout });

    private static Task<int> DrawsAsync(IPage page) => page.EvaluateAsync<int>("() => window.__draws");

    private static Task<string> DecorationAsync(IPage page) =>
        page.EvaluateAsync<string>("() => getComputedStyle(document.body, '::before').backgroundImage");

    // Ein Streifen links neben der Karte: Dort ist außer dem Hintergrund nichts.
    private static Task<byte[]> BesideCardAsync(IPage page) =>
        page.ScreenshotAsync(new() { Clip = new() { X = 0, Y = 90, Width = 320, Height = 650 } });

    private static async Task<UiSession> OpenAsync(
        string path = "/login", string theme = "aurora", ReducedMotion motion = ReducedMotion.NoPreference, string script = Probe)
    {
        var session = await Browsers.NewSessionAsync();
        await session.DisableConditionalUiAsync();
        await session.Context.AddInitScriptAsync($"localStorage.getItem('colorTheme') ?? localStorage.setItem('colorTheme', '{theme}')");
        await session.Context.AddInitScriptAsync(script);
        await session.Page.EmulateMediaAsync(new() { ReducedMotion = motion });
        await session.Page.GotoAsync(path);
        await Expect(session.Page.GetByRole(AriaRole.Heading, new() { Level = 1 })).ToBeVisibleAsync();
        return session;
    }

    private static async Task AssertNothingIsDrawnAsync(IPage page)
    {
        var before = await DrawsAsync(page);
        await page.WaitForTimeoutAsync(800);
        await Assert.That(await DrawsAsync(page)).IsEqualTo(before);
    }

    [Test]
    [Arguments("/login")]
    [Arguments("/register")]
    public async Task Aurora_AppearsOnSignInAndRegistration(string path)
    {
        await using var session = await OpenAsync(path, motion: ReducedMotion.Reduce);
        var page = session.Page;

        await ExpectStateAsync(page, "still");

        // Der CSS-Schmuck ist zurückgetreten; was ohne das Element fehlt, stammt also vom Nordlicht.
        await Assert.That(await DecorationAsync(page)).IsEqualTo("none");
        var shown = await BesideCardAsync(page);
        await Aurora(page).EvaluateAsync("e => e.style.display = 'none'");
        await Assert.That((await BesideCardAsync(page)).SequenceEqual(shown)).IsFalse();
        // Bedienung unverändert: Der Effekt nimmt keine Klicks an.
        await Assert.That(await page.EvaluateAsync<string>("() => document.elementFromPoint(10, 400).tagName"))
            .IsNotEqualTo("CANVAS");
    }

    [Test]
    [Arguments("slate")]
    [Arguments("forest")]
    [Arguments("contrast")]
    public async Task CalmThemes_ShowNoAurora(string theme)
    {
        await using var session = await OpenAsync(theme: theme);

        await ExpectStateAsync(session.Page, "off");

        await Assert.That(await session.Page.EvaluateAsync<int>("() => window.__gl.length")).IsEqualTo(0);
    }

    [Test]
    public async Task Aurora_FollowsThemeAndAppearance()
    {
        await using var session = await OpenAsync(motion: ReducedMotion.Reduce);
        var page = session.Page;
        await ExpectStateAsync(page, "still");
        var light = await BesideCardAsync(page);

        await page.Field("Darstellung").SelectOptionAsync("dark");
        var dark = await BesideCardAsync(page);
        await page.EvaluateAsync("() => document.documentElement.setAttribute('data-theme', 'sunset')");
        var sunset = await BesideCardAsync(page);

        await Assert.That(dark.SequenceEqual(light)).IsFalse();
        await Assert.That(sunset.SequenceEqual(dark)).IsFalse();
        await page.EvaluateAsync("() => document.documentElement.setAttribute('data-theme', 'slate')");
        await ExpectStateAsync(page, "off");
        await page.EvaluateAsync("() => document.documentElement.setAttribute('data-theme', 'sunset')");
        await ExpectStateAsync(page, "still");
        await Assert.That((await BesideCardAsync(page)).SequenceEqual(sunset)).IsTrue();
        await AssertNothingIsDrawnAsync(page);
    }

    [Test]
    public async Task Aurora_ComesToRest()
    {
        await using var session = await OpenAsync();
        var page = session.Page;
        await ExpectStateAsync(page, "moving", 2000);
        var early = await BesideCardAsync(page);
        await page.WaitForTimeoutAsync(500);
        await Assert.That((await BesideCardAsync(page)).SequenceEqual(early)).IsFalse();

        // Spätestens 5 Sekunden nach dem Beginn; ein wenig Spielraum für den Testrechner.
        await ExpectStateAsync(page, "still", 5000);

        await AssertNothingIsDrawnAsync(page);
        var rest = await BesideCardAsync(page);
        await page.WaitForTimeoutAsync(500);
        await Assert.That((await BesideCardAsync(page)).SequenceEqual(rest)).IsTrue();
    }

    [Test]
    public async Task ReducedMotion_ShowsStillImage()
    {
        await using var session = await OpenAsync(motion: ReducedMotion.Reduce);

        await ExpectStateAsync(session.Page, "still", 2000);

        await Assert.That(await DrawsAsync(session.Page)).IsBetween(1, 2);
        await AssertNothingIsDrawnAsync(session.Page);
    }

    [Test]
    public async Task ReducedMotion_SwitchedOnWhileMoving_StopsAtOnce()
    {
        await using var session = await OpenAsync();
        await ExpectStateAsync(session.Page, "moving", 2000);

        await session.Page.EmulateMediaAsync(new() { ReducedMotion = ReducedMotion.Reduce });

        await ExpectStateAsync(session.Page, "still", 1000);
        await AssertNothingIsDrawnAsync(session.Page);
    }

    [Test]
    public async Task LeavingThePage_ReleasesTheAurora()
    {
        await using var session = await OpenAsync();
        var page = session.Page;
        await ExpectStateAsync(page, "moving", 2000);

        await page.GetByRole(AriaRole.Link, new() { Name = "Passwort vergessen?" }).ClickAsync();

        await Expect(Aurora(page)).ToHaveCountAsync(0);
        await AssertNothingIsDrawnAsync(page);
        await Assert.That(await page.EvaluateAsync<bool>("() => window.__gl.every(c => c.isContextLost())")).IsTrue();
    }

    [Test]
    public async Task WithoutWebGl_SignInStillWorks()
    {
        const string blocked = """
            const get = HTMLCanvasElement.prototype.getContext;
            HTMLCanvasElement.prototype.getContext = function (type, ...rest) {
                return type === 'webgl' ? null : get.call(this, type, ...rest);
            };
            """;
        var address = await Ui.NewConfirmedAccountAsync();
        await using var session = await OpenAsync(script: blocked);
        var page = session.Page;

        await ExpectStateAsync(page, "unavailable");

        await Assert.That(await DecorationAsync(page)).Contains("radial-gradient");
        await Expect(page.GetByRole(AriaRole.Alert)).ToHaveCountAsync(0);
        await page.FillSignInAsync(address);
        await page.ExpectPathAsync("/profile");
    }

    [Test]
    public async Task LostContext_ShowsTheUsualBackground()
    {
        await using var session = await OpenAsync();
        var page = session.Page;
        await ExpectStateAsync(page, "moving", 2000);

        await page.EvaluateAsync("() => window.__gl[0].getExtension('WEBGL_lose_context').loseContext()");

        await ExpectStateAsync(page, "unavailable");
        await Assert.That(await DecorationAsync(page)).Contains("radial-gradient");
        await Assert.That(await page.EvaluateAsync<int>(
            "() => document.getAnimations().filter(a => a.effect.pseudoElement === '::before').length")).IsEqualTo(0);
    }
}
