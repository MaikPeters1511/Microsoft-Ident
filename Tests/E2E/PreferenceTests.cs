using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace App.E2E;

public class PreferenceTests
{
    private static Task<string> BackgroundAsync(IPage page) =>
        page.EvaluateAsync<string>("() => getComputedStyle(document.body).backgroundColor");

    [Test]
    public async Task LanguageAndTheme_ApplyImmediately_AndSurviveReload()
    {
        await using var session = await Browsers.NewSessionAsync(ColorScheme.Light);
        var page = session.Page;
        await page.GotoAsync("/login");
        var light = await BackgroundAsync(page);

        await page.Field("Sprache").SelectOptionAsync("en");
        await page.GetByLabel("Appearance").SelectOptionAsync("dark");
        await Expect(page.GetByRole(AriaRole.Heading, new() { Name = "Sign in" })).ToBeVisibleAsync();
        var dark = await BackgroundAsync(page);
        await Assert.That(dark).IsNotEqualTo(light);

        await page.ReloadAsync();
        await Expect(page.GetByRole(AriaRole.Heading, new() { Name = "Sign in" })).ToBeVisibleAsync();
        await Assert.That(await BackgroundAsync(page)).IsEqualTo(dark);
    }

    [Test]
    public async Task SystemTheme_FollowsTheOperatingSystem()
    {
        await using var session = await Browsers.NewSessionAsync(ColorScheme.Light);
        var page = session.Page;
        await page.GotoAsync("/login");
        var light = await BackgroundAsync(page);

        await page.EmulateMediaAsync(new() { ColorScheme = ColorScheme.Dark });

        await Assert.That(await BackgroundAsync(page)).IsNotEqualTo(light);
    }
}
