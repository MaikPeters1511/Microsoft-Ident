using System.Text.RegularExpressions;

namespace App.Domain.Tests.Repository;

/// <summary>Definition of Done: Jedes Scenario der Spec ist durch einen Test abgedeckt.</summary>
public partial class SpecCoverageTests
{
    [Test]
    public async Task EveryScenario_HasATest()
    {
        // Offene Change-Specs und die dauerhaften Capability-Specs; archivierte Changes zählen nicht mehr.
        var scenarios = new[] { "UserStories", "UserStories/specs" }
            .SelectMany(d => Directory.EnumerateFiles(Path.Combine(RepositoryFiles.Root, d), "*.openspec.md"))
            .SelectMany(f => SpecScenario().Matches(File.ReadAllText(f)))
            .Select(m => m.Groups[1].Value.Trim()).Distinct().ToList();
        var executable = Directory
            .EnumerateFiles(Path.Combine(RepositoryFiles.Root, "Tests/Specs/Features"), "*.feature")
            .SelectMany(f => FeatureScenario().Matches(File.ReadAllText(f)))
            .Select(m => m.Groups[1].Value.Trim()).ToHashSet();
        var listed = Row().Matches(RepositoryFiles.Read("Tests/spec-coverage.md"))
            .ToDictionary(m => m.Groups[1].Value.Trim(), m => (File: m.Groups[2].Value, Name: m.Groups[3].Value));

        var missing = scenarios.Where(s => !executable.Contains(s) && !listed.ContainsKey(s));
        // Ein Verweis zählt nur, wenn Datei und Testname wirklich existieren.
        var broken = listed.Where(l => !File.Exists(Path.Combine(RepositoryFiles.Root, l.Value.File))
            || !RepositoryFiles.Read(l.Value.File).Contains(l.Value.Name)).Select(l => l.Key);
        var obsolete = listed.Keys.Where(k => !scenarios.Contains(k));

        await Assert.That(scenarios.Count).IsGreaterThan(70);
        await Assert.That(string.Join(" | ", missing)).IsEqualTo("");
        await Assert.That(string.Join(" | ", broken)).IsEqualTo("");
        await Assert.That(string.Join(" | ", obsolete)).IsEqualTo("");
    }

    [GeneratedRegex(@"^##### Scenario: (.+)$", RegexOptions.Multiline)]
    private static partial Regex SpecScenario();

    [GeneratedRegex(@"^\s*Scenario(?: Outline)?: (.+)$", RegexOptions.Multiline)]
    private static partial Regex FeatureScenario();

    [GeneratedRegex(@"^\| (.+?) \| `(.+?)` \| `(.+?)` \|\s*$", RegexOptions.Multiline)]
    private static partial Regex Row();
}
