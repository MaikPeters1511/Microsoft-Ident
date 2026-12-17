using System.Text.RegularExpressions;

namespace App.Domain.Tests.Repository;

/// <summary>Das Handbuch muss zu den Befehlen passen, die es gibt.</summary>
public partial class OperationsHandbookTests
{
    private const string Handbook = "docs/betrieb/handbuch.md";

    [Test]
    public async Task EveryOperationsCommand_IsDescribed()
    {
        var host = HostCommand().Matches(RepositoryFiles.Read("deploy/ops.sh"))
            .Select(m => $"deploy/ops.sh {m.Groups[1].Value}").ToList();
        var container = new[]
            {
                "src/Api/Operations/DeliveryCommands.cs", "src/Api/Operations/SessionCommands.cs",
                "src/Api/Operations/DeletionCommands.cs",
            }
            .SelectMany(file => ApiCommand().Matches(RepositoryFiles.Read(file)))
            .Select(m => m.Groups[1].Value).Distinct().ToList();
        var text = RepositoryFiles.Read(Handbook);

        await Assert.That(host.Count).IsGreaterThanOrEqualTo(6);
        await Assert.That(container.Count).IsGreaterThanOrEqualTo(5);
        await Assert.That(string.Join(" | ", host.Concat(container)
            .Where(c => !Regex.IsMatch(text, Regex.Escape(c) + @"(?![\w-])")))).IsEqualTo("");
    }

    [Test]
    public async Task EveryHandbookLink_LeadsSomewhere()
    {
        var folder = Path.GetDirectoryName(Path.Combine(RepositoryFiles.Root, Handbook))!;
        var links = Link().Matches(RepositoryFiles.Read(Handbook)).Select(m => m.Groups[1].Value)
            .Where(l => !l.Contains("://", StringComparison.Ordinal)).ToList();
        var broken = links.Where(link =>
        {
            var parts = link.Split('#', 2);
            var file = parts[0].Length == 0 ? Path.Combine(RepositoryFiles.Root, Handbook) : Path.Combine(folder, parts[0]);
            if (!File.Exists(file) && !Directory.Exists(file)) return true;
            return parts.Length == 2 && !Heading().Matches(File.ReadAllText(file)).Select(m => Anchor(m.Groups[1].Value))
                .Contains(parts[1]);
        });

        await Assert.That(links.Count).IsGreaterThan(5);
        await Assert.That(string.Join(" | ", broken)).IsEqualTo("");
    }

    // Wie GitHub aus einer Überschrift den Anker bildet.
    private static string Anchor(string heading) =>
        NotInAnchor().Replace(heading.Trim().ToLowerInvariant(), "").Replace(' ', '-');

    [GeneratedRegex(@"^  ([a-z][a-z-]*)\)\s*$", RegexOptions.Multiline)]
    private static partial Regex HostCommand();

    [GeneratedRegex("\"((?:delivery|sessions|account-deletions)-[a-z-]+)\"")]
    private static partial Regex ApiCommand();

    [GeneratedRegex(@"\]\(([^)\s]+)\)")]
    private static partial Regex Link();

    [GeneratedRegex(@"^#{1,6} (.+)$", RegexOptions.Multiline)]
    private static partial Regex Heading();

    [GeneratedRegex(@"[^\p{L}\p{N} _-]")]
    private static partial Regex NotInAnchor();
}
