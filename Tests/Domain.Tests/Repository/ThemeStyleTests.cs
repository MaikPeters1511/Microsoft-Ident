using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using App.Domain.Accounts;

namespace App.Domain.Tests.Repository;

/// <summary>Ein Theme steht an mehreren Stellen: Domain, Styles, Übersetzungen und Frontend müssen zusammenpassen.</summary>
public partial class ThemeStyleTests
{
    private static string Styles => RepositoryFiles.Read("src/web/src/_themes.scss");

    private static IEnumerable<string> Codes() => Enum.GetValues<ColorTheme>().Select(t => t.Code());

    private static string Block(string code)
    {
        var start = Styles.IndexOf($"[data-theme=\"{code}\"]", StringComparison.Ordinal);
        if (start < 0) throw new InvalidOperationException($"Kein Block für {code}.");
        var open = Styles.IndexOf('{', start);
        var depth = 0;
        for (var i = open; i < Styles.Length; i++)
        {
            if (Styles[i] == '{') depth++;
            if (Styles[i] == '}' && --depth == 0) return Styles[open..i];
        }
        throw new InvalidOperationException($"Block für {code} ist nicht geschlossen.");
    }

    [Test]
    public async Task EveryTheme_HasStyles_Translations_AndIsKnownToTheFrontend()
    {
        var findings = new List<string>();
        var start = RepositoryFiles.Read("src/web/public/theme-init.js");
        var list = RepositoryFiles.Read("src/web/src/app/core/color-themes.ts");
        foreach (var code in Codes())
        {
            if (!Styles.Contains($"[data-theme=\"{code}\"]", StringComparison.Ordinal)) findings.Add($"{code}: keine Styles");
            if (!start.Contains($"'{code}'", StringComparison.Ordinal)) findings.Add($"{code}: fehlt in theme-init.js");
            if (!list.Contains($"'{code}'", StringComparison.Ordinal)) findings.Add($"{code}: fehlt in color-themes.ts");
            foreach (var language in new[] { "de", "en" })
            {
                using var json = JsonDocument.Parse(RepositoryFiles.Read($"src/web/public/i18n/{language}.json"));
                if (!json.RootElement.GetProperty("themes").TryGetProperty(code, out var texts)
                    || !texts.TryGetProperty("name", out _) || !texts.TryGetProperty("description", out _))
                    findings.Add($"{code}: Texte {language}");
            }
        }

        await Assert.That(string.Join(" | ", findings)).IsEqualTo("");
    }

    // Die automatische Prüfung im Browser kann Kontraste auf Verläufen nicht sicher bewerten; deshalb hier gerechnet.
    // Geprüft wird weißer Text auf jeder Zwischenfarbe, auch abgedunkelt wie beim Darüberfahren.
    [Test]
    public async Task WhiteText_IsReadable_OnEveryGradientOfEveryTheme()
    {
        var findings = new List<string>();
        foreach (var code in Codes())
        {
            var block = Block(code);
            var brand = Brand().Match(block);
            var hero = HeroGradient().Match(block);
            if (!brand.Success || !hero.Success)
            {
                findings.Add($"{code}: Verläufe nicht gefunden");
                continue;
            }
            var button = new[] { brand.Groups[1].Value, brand.Groups[2].Value };
            var header = Hex().Matches(hero.Value).Select(m => m.Value).ToArray();
            foreach (var (name, stops) in new[] { ("Knopf", button), ("Profilkopf", header) })
            foreach (var brightness in new[] { 1.0, 0.9 })
            {
                var worst = Worst(stops, brightness);
                if (worst < 4.5)
                    findings.Add($"{code} {name} (Helligkeit {brightness.ToString(CultureInfo.InvariantCulture)}): {worst:F2}:1");
            }
        }

        await Assert.That(string.Join(" | ", findings)).IsEqualTo("");
    }

    [Test]
    public async Task NorthernLights_ExistExactlyForTheLivelyThemes()
    {
        string[] lively = ["aurora", "sunset", "berry"];
        var findings = Codes().Where(code =>
        {
            var block = Block(code);
            var expected = lively.Contains(code);
            return block.Contains("@include lights(", StringComparison.Ordinal) != expected
                || block.Contains("@include no-lights;", StringComparison.Ordinal) == expected;
        }).ToList();

        await Assert.That(string.Join(" | ", findings)).IsEqualTo("");
    }

    [Test]
    public async Task Styles_LoadNothingFromOtherServers()
    {
        var sources = new[] { "src/web/src/_themes.scss", "src/web/src/styles.scss" }.Select(RepositoryFiles.Read);

        await Assert.That(sources.Any(s => Remote().IsMatch(s))).IsFalse();
    }

    private static double Worst(string[] stops, double brightness)
    {
        var worst = double.MaxValue;
        for (var i = 0; i + 1 < stops.Length; i++)
        {
            var (from, to) = (Rgb(stops[i]), Rgb(stops[i + 1]));
            for (var step = 0; step <= 200; step++)
            {
                var color = from.Select((c, n) => (c + (to[n] - c) * step / 200.0) * brightness).ToArray();
                var text = Luminance([brightness, brightness, brightness]);
                worst = Math.Min(worst, (text + 0.05) / (Luminance(color) + 0.05));
            }
        }
        return worst;
    }

    private static double[] Rgb(string hex) =>
        [.. Enumerable.Range(0, 3).Select(i => Convert.ToInt32(hex.Substring(1 + 2 * i, 2), 16) / 255.0)];

    private static double Luminance(double[] color)
    {
        var linear = color.Select(c => c <= 0.04045 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4)).ToArray();
        return 0.2126 * linear[0] + 0.7152 * linear[1] + 0.0722 * linear[2];
    }

    [GeneratedRegex(@"@include brand\((#[0-9a-f]{6}), (#[0-9a-f]{6})\)")]
    private static partial Regex Brand();

    [GeneratedRegex(@"--hero-gradient: [^;]+;")]
    private static partial Regex HeroGradient();

    [GeneratedRegex("#[0-9a-f]{6}")]
    private static partial Regex Hex();

    [GeneratedRegex(@"url\(\s*['""]?https?:|@import\s+(url\()?['""]?https?:")]
    private static partial Regex Remote();
}
