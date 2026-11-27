using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace App.E2E;

public class MotionTests
{
    // Dauer samt Verzögerung und Wiederholungen in Millisekunden; endlos ergibt -1.
    private const string Durations = """
        () => document.getAnimations().map(a => {
            const end = a.effect.getComputedTiming().endTime;
            return Number.isFinite(end) ? Math.round(end) : -1;
        })
        """;

    private static async Task<int[]> AnimationsOnSignInAsync(ReducedMotion motion, string theme = "aurora")
    {
        await using var session = await Browsers.NewSessionAsync();
        await session.Context.AddInitScriptAsync($"localStorage.setItem('colorTheme', '{theme}')");
        await session.Page.EmulateMediaAsync(new() { ReducedMotion = motion });
        await session.Page.GotoAsync("/login");
        await Expect(session.Page.GetByRole(AriaRole.Heading, new() { Level = 1 })).ToBeVisibleAsync();
        return await session.Page.EvaluateAsync<int[]>(Durations);
    }

    // WCAG 2.2.2: Bewegung, die von selbst beginnt und länger als 5 Sekunden dauert, müsste anhaltbar sein.
    [Test]
    [Arguments("aurora")]
    [Arguments("sunset")]
    public async Task Motion_EndsWithinFiveSeconds(string theme)
    {
        var durations = await AnimationsOnSignInAsync(ReducedMotion.NoPreference, theme);

        await Assert.That(durations).IsNotEmpty();
        await Assert.That(durations.Where(d => d is < 0 or > 5000)).IsEmpty();
    }

    [Test]
    public async Task ReducedMotion_ShowsNoAnimation() =>
        await Assert.That(await AnimationsOnSignInAsync(ReducedMotion.Reduce)).IsEmpty();
}
