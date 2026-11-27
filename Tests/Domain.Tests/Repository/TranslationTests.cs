using System.Text.Json;
using System.Text.RegularExpressions;

namespace App.Domain.Tests.Repository;

public partial class TranslationTests
{
    private static readonly string WebApp = Path.Combine(RepositoryFiles.Root, "src/web/src/app");

    private static IEnumerable<string> Sources() => Directory.EnumerateFiles(WebApp, "*.*", SearchOption.AllDirectories)
        .Where(f => f.EndsWith(".ts", StringComparison.Ordinal) || f.EndsWith(".html", StringComparison.Ordinal));

    private static HashSet<string> Keys(string language)
    {
        var result = new HashSet<string>(StringComparer.Ordinal);
        void Walk(JsonElement element, string prefix)
        {
            foreach (var property in element.EnumerateObject())
                if (property.Value.ValueKind == JsonValueKind.Object) Walk(property.Value, $"{prefix}{property.Name}.");
                else result.Add(prefix + property.Name);
        }
        using var document = JsonDocument.Parse(RepositoryFiles.Read($"src/web/public/i18n/{language}.json"));
        Walk(document.RootElement, "");
        return result;
    }

    [Test]
    [Arguments("de")]
    [Arguments("en")]
    public async Task EveryUsedKey_IsTranslated(string language)
    {
        var used = Sources().SelectMany(file =>
        {
            var text = File.ReadAllText(file);
            return DirectKey().Matches(text).Concat(ListedKey().Matches(text)).Select(m => m.Groups[1].Value);
        }).ToHashSet();

        await Assert.That(used.Count).IsGreaterThan(100);
        await Assert.That(string.Join(", ", used.Except(Keys(language)).Order())).IsEqualTo("");
    }

    // Zusammengesetzte Schlüssel findet die Suche nicht; ihre möglichen Werte stehen hier.
    [Test]
    [Arguments("de")]
    [Arguments("en")]
    public async Task EveryComposedKey_IsTranslated(string language)
    {
        string[] actions = ["grant", "revoke", "block", "unblock", "resetTwoFactor", "resend"];
        string[] confirmed = ["grant", "revoke", "block", "resetTwoFactor"];
        var expected = new[] { "roles.User", "roles.Administrator" }
            .Concat(actions.Select(a => $"admin.actions.{a}"))
            .Concat(confirmed.Select(a => $"admin.warnings.{a}"))
            .Concat(["admin.hints.needsFactor", "admin.hints.revokeFirst"])
            .Concat(new[] { "aurora", "slate", "forest", "sunset", "berry", "contrast" }
                .SelectMany(code => new[] { $"themes.{code}.name", $"themes.{code}.description" }));
        var prefixes = Sources().SelectMany(f => ComposedKey().Matches(File.ReadAllText(f)))
            .Select(m => m.Groups[1].Value).Distinct().Order();

        await Assert.That(string.Join(", ", expected.Except(Keys(language)))).IsEqualTo("");
        // Ein neuer zusammengesetzter Schlüssel muss oben ergänzt werden.
        await Assert.That(string.Join(", ", prefixes)).IsEqualTo("admin.actions., admin.hints., admin.warnings., roles., themes.");
    }

    [Test]
    public async Task Templates_ContainNoHardcodedText()
    {
        var findings = new List<string>();
        foreach (var file in Sources())
        {
            var source = File.ReadAllText(file);
            var template = file.EndsWith(".html", StringComparison.Ordinal)
                ? source
                : string.Join("\n", InlineTemplate().Matches(source).Select(m => m.Groups[1].Value));
            findings.AddRange(StaticLabel().Matches(template).Select(m => $"{Path.GetFileName(file)}: {m.Value}"));
            var text = Markup().Replace(template, "\n");
            findings.AddRange(text.Split('\n').Select(l => l.Trim())
                .Where(l => Word().IsMatch(l) && l != "App") // Produktname
                .Select(l => $"{Path.GetFileName(file)}: {l}"));
        }

        await Assert.That(string.Join(" | ", findings)).IsEqualTo("");
    }

    [GeneratedRegex(@"\bt\('([A-Za-z0-9_.]+)'(?!\s*\+)")]
    private static partial Regex DirectKey();

    [GeneratedRegex(@"'((?:errors|passkeys|admin\.errors|secondFactor)\.[A-Za-z0-9_.]*[A-Za-z0-9_])'")]
    private static partial Regex ListedKey();

    [GeneratedRegex(@"t\('([A-Za-z0-9_.]+\.)'\s*\+")]
    private static partial Regex ComposedKey();

    [GeneratedRegex(@"template:\s*`(.*?)`", RegexOptions.Singleline)]
    private static partial Regex InlineTemplate();

    [GeneratedRegex("""(?<![\[\w.-])(?:aria-label|title|placeholder|alt)="[^"]*\p{L}{2}[^"]*" """, RegexOptions.IgnorePatternWhitespace)]
    private static partial Regex StaticLabel();

    // Kommentare, Interpolationen, Tags (auch mit ">" in Attributwerten) und Kontrollblöcke.
    [GeneratedRegex("""<!--.*?-->|\{\{.*?\}\}|<[^<>"]*(?:"[^"]*"[^<>"]*)*>|@[a-z]+(?:\s[^\n{}]*)?\{|[{}]""", RegexOptions.Singleline)]
    private static partial Regex Markup();

    [GeneratedRegex(@"\p{L}{2}")]
    private static partial Regex Word();
}
