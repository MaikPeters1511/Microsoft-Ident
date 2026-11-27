using App.Domain.Accounts;

namespace App.Domain.Tests;

public class ColorThemeTests
{
    [Test]
    [Arguments("aurora", ColorTheme.Aurora)]
    [Arguments("slate", ColorTheme.Slate)]
    [Arguments("forest", ColorTheme.Forest)]
    [Arguments("sunset", ColorTheme.Sunset)]
    [Arguments("berry", ColorTheme.Berry)]
    [Arguments("contrast", ColorTheme.Contrast)]
    public async Task KnownCodes_AreRecognised_BothWays(string code, ColorTheme expected)
    {
        await Assert.That(ColorThemes.TryParse(code, out var theme)).IsTrue();
        await Assert.That(theme).IsEqualTo(expected);
        await Assert.That(expected.Code()).IsEqualTo(code);
    }

    [Test]
    [Arguments("Aurora")]
    [Arguments("1")]
    [Arguments(" slate ")]
    [Arguments("")]
    [Arguments(null)]
    [Arguments("neon")]
    public async Task AnythingElse_IsRejected(string? code) =>
        await Assert.That(ColorThemes.TryParse(code, out _)).IsFalse();

    [Test]
    public async Task EveryValue_HasExactlyOneCode()
    {
        var codes = Enum.GetValues<ColorTheme>().Select(t => t.Code()).ToList();

        await Assert.That(codes.Distinct().Count()).IsEqualTo(Enum.GetValues<ColorTheme>().Length);
        await Assert.That(codes.All(c => ColorThemes.TryParse(c, out _))).IsTrue();
    }
}
