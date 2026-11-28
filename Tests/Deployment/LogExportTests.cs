using System.Net;
using System.Text.RegularExpressions;

namespace App.Deployment.Tests;

[NotInParallel]
public partial class LogExportTests
{
    [Test]
    public async Task EveryContainer_LimitsItsLogs()
    {
        var stack = await Stack.GetAsync();
        foreach (var service in new[] { "db", "migrate", "api", "web" })
        {
            var setting = await Docker.RunAsync(["inspect", "-f",
                "{{.HostConfig.LogConfig.Type}} {{index .HostConfig.LogConfig.Config \"max-size\"}} "
                + "{{index .HostConfig.LogConfig.Config \"max-file\"}}", await stack.ContainerAsync(service)]);

            await Assert.That(setting.Output.Trim()).IsEqualTo("local 20m 5");
        }
    }

    private static async Task<(Stack Stack, string Folder, Dictionary<string, string> Environment)> ArrangeAsync()
    {
        var stack = await Stack.GetAsync();
        var folder = Directory.CreateTempSubdirectory("app-logs-").FullName;
        return (stack, folder, new() { ["LOG_DIR"] = folder });
    }

    /// <summary>Eine Anfrage, deren Pfad in den Protokollen von Eingang und API wiederzufinden ist.</summary>
    private static async Task<string> MarkAsync(Stack stack)
    {
        var marker = $"protokollmarke-{Guid.NewGuid():N}";
        await LogTests.TlsAsync(stack, LogTests.Request("GET", $"/api/{marker}"));
        await Task.Delay(1000);
        return marker;
    }

    private static string[] Exports(string folder) =>
        [.. Directory.GetFiles(folder, "app-logs-*.log").Order()];

    private static string Saved(string folder) => string.Concat(Exports(folder).Select(File.ReadAllText));

    private static async Task ExportAsync(Stack stack, Dictionary<string, string> environment)
    {
        var result = await stack.OpsAsync(environment, "logs");
        if (result.Code != 0) throw new InvalidOperationException(result.Output);
    }

    /// <summary>Zeilen ohne die Auffüllung hinter dem Dienstnamen.</summary>
    private static HashSet<string> Lines(string logs) =>
        [.. logs.Split('\n').Select(l => Padding().Replace(l, " | ")).Where(l => LogLine().IsMatch(l))];

    [GeneratedRegex(@"\s+\| ")]
    private static partial Regex Padding();

    [GeneratedRegex(@"^(db|migrate|api|web)-\d+ \| \d{4}-\d\d-\d\dT[\d:.]+Z ")]
    private static partial Regex LogLine();

    [Test]
    public async Task NewLines_AreSavedWithoutGaps()
    {
        var (stack, folder, environment) = await ArrangeAsync();
        var first = await MarkAsync(stack);
        await ExportAsync(stack, environment);
        var between = await MarkAsync(stack);
        await Task.Delay(2000);

        var result = await stack.OpsAsync(environment, "logs");

        await Assert.That(result.Code).IsEqualTo(0);
        await Assert.That(Exports(folder).Length).IsEqualTo(2);
        await Assert.That(Saved(folder)).Contains(first).And.Contains(between);
        await Assert.That(result.Output).DoesNotContain(between).And.DoesNotContain("GET /api");
        // Alles, was Docker bis zur Marke kennt, steht auch in den Sicherungen.
        var all = Lines((await stack.ComposeAsync(["logs", "--no-color", "--timestamps", "db", "migrate", "api", "web"])).Output);
        var limit = Lines(Saved(folder)).Where(l => l.Contains(between)).Select(l => l.Split(" | ")[1][..19]).Max()!;
        var missing = all.Where(l => string.CompareOrdinal(l.Split(" | ")[1][..19], limit) < 0)
            .Except(Lines(Saved(folder))).ToList();
        await Assert.That(missing).IsEmpty();
        foreach (var service in new[] { "db-1", "migrate-1", "api-1", "web-1" })
            await Assert.That(Saved(folder)).Contains(service);
    }

    [Test]
    public async Task SavedLogs_AreReadableOnlyByTheRunningAccount()
    {
        var (stack, folder, environment) = await ArrangeAsync();

        await ExportAsync(stack, environment);

        var files = Directory.GetFiles(folder);
        await Assert.That(files.Length).IsEqualTo(2); // Protokoll und Stand
        foreach (var file in files)
            if (!OperatingSystem.IsWindows())
                await Assert.That(File.GetUnixFileMode(file)).IsEqualTo(UnixFileMode.UserRead | UnixFileMode.UserWrite);
    }

    [Test]
    [Arguments("docker")]
    [Arguments("read-only")]
    public async Task FailedExport_IsCaughtUpByTheNextRun(string failure)
    {
        var (stack, folder, environment) = await ArrangeAsync();
        await ExportAsync(stack, environment);
        var state = File.ReadAllText(Path.Combine(folder, ".app-logs-state"));
        var before = Exports(folder);
        var marker = await MarkAsync(stack);
        await Task.Delay(1100);
        var broken = new Dictionary<string, string>(environment);
        if (failure == "docker") broken["DOCKER_HOST"] = "unix:///gibt/es/nicht";
        if (!OperatingSystem.IsWindows() && failure == "read-only")
            File.SetUnixFileMode(folder, UnixFileMode.UserRead | UnixFileMode.UserExecute);
        CommandResult result;
        try { result = await stack.OpsAsync(broken, "logs"); }
        finally
        {
            if (!OperatingSystem.IsWindows())
                File.SetUnixFileMode(folder, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }

        await Assert.That(result.Code).IsNotEqualTo(0);
        await Assert.That(result.Output).DoesNotContain(marker);
        await Assert.That(Exports(folder)).IsEquivalentTo(before);
        await Assert.That(Directory.GetFiles(folder, ".partial-*")).IsEmpty();
        await Assert.That(File.ReadAllText(Path.Combine(folder, ".app-logs-state"))).IsEqualTo(state);

        await ExportAsync(stack, environment);
        await Assert.That(Saved(folder)).Contains(marker);
    }

    [Test]
    [Arguments("")]
    [Arguments("relativ/pfad")]
    [Arguments("missing")]
    public async Task MissingLogFolder_IsNotCreated(string kind)
    {
        var (stack, folder, environment) = await ArrangeAsync();
        environment["LOG_DIR"] = kind == "missing" ? Path.Combine(folder, "gibt-es-nicht") : kind;

        var result = await stack.OpsAsync(environment, "logs");

        await Assert.That(result.Code).IsNotEqualTo(0);
        await Assert.That(result.Output).Contains("LOG_DIR");
        await Assert.That(Directory.GetFileSystemEntries(folder)).IsEmpty();
        await Assert.That(Directory.Exists(Path.Combine(Docker.Root, "relativ"))).IsFalse();
    }

    [Test]
    public async Task SimultaneousRuns_LoseNothing()
    {
        var (stack, folder, environment) = await ArrangeAsync();
        var marker = await MarkAsync(stack);

        var results = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => stack.OpsAsync(environment, "logs")));

        await Assert.That(results.Select(r => r.Code).Distinct().Single()).IsEqualTo(0);
        await Assert.That(Exports(folder).Length).IsEqualTo(4);
        foreach (var file in Exports(folder))
        {
            var content = File.ReadAllText(file);
            await Assert.That(content).Contains(marker);
            await Assert.That(content.Split('\n', StringSplitOptions.RemoveEmptyEntries)
                .Where(l => !LogLine().IsMatch(Padding().Replace(l, " | ")))).IsEmpty();
        }
        await Assert.That(Directory.GetFiles(folder, ".partial-*")).IsEmpty();
    }

    private static string OldExport(string folder, TimeSpan age, string content = "alt\n")
    {
        var at = DateTimeOffset.UtcNow - age;
        var path = Path.Combine(folder, $"app-logs-{at:yyyyMMdd'T'HHmmss'Z'}-{at.ToUnixTimeSeconds()}-1.log");
        File.WriteAllText(path, content);
        return path;
    }

    [Test]
    public async Task ExpiredLogs_AreDeleted()
    {
        var (stack, folder, environment) = await ArrangeAsync();
        var expired = OldExport(folder, TimeSpan.FromDays(15));
        var kept = OldExport(folder, TimeSpan.FromDays(13));
        var leftover = Path.Combine(folder, ".partial-" + Path.GetFileName(OldExport(folder, TimeSpan.FromDays(16))));
        File.Move(Path.Combine(folder, Path.GetFileName(leftover)[".partial-".Length..]), leftover);

        await ExportAsync(stack, environment);

        await Assert.That(File.Exists(expired)).IsFalse();
        await Assert.That(File.Exists(leftover)).IsFalse();
        await Assert.That(File.Exists(kept)).IsTrue();
        await Assert.That(Exports(folder).Length).IsEqualTo(2);
    }

    [Test]
    public async Task FailedExport_DeletesNothing()
    {
        var (stack, folder, environment) = await ArrangeAsync();
        var expired = OldExport(folder, TimeSpan.FromDays(40));
        environment["DOCKER_HOST"] = "unix:///gibt/es/nicht";

        await Assert.That((await stack.OpsAsync(environment, "logs")).Code).IsNotEqualTo(0);

        await Assert.That(File.Exists(expired)).IsTrue();
    }

    [Test]
    public async Task ForeignFiles_InTheLogFolder_AreKept()
    {
        var (stack, folder, environment) = await ArrangeAsync();
        string[] names = ["notiz.txt", "app-logs-notiz.log", "app-logs-20200101T000000Z-1577836800.log",
            "anderes-20200101T000000Z-1577836800-1.log"];
        foreach (var name in names)
        {
            File.WriteAllText(Path.Combine(folder, name), "bleibt");
            File.SetLastWriteTimeUtc(Path.Combine(folder, name), DateTime.UtcNow.AddYears(-3));
        }

        await ExportAsync(stack, environment);

        foreach (var name in names) await Assert.That(File.ReadAllText(Path.Combine(folder, name))).IsEqualTo("bleibt");
    }

    [Test]
    [Arguments("0")]
    [Arguments("-1")]
    [Arguments("1.5")]
    [Arguments("viele")]
    [Arguments("")]
    public async Task InvalidLogRetention_WritesAndDeletesNothing(string days)
    {
        var (stack, folder, environment) = await ArrangeAsync();
        OldExport(folder, TimeSpan.FromDays(40));
        environment["LOG_RETENTION_DAYS"] = days;
        var before = BackupTests.Snapshot(folder);

        var result = await stack.OpsAsync(environment, "logs");

        await Assert.That(result.Code).IsNotEqualTo(0);
        await Assert.That(result.Output).Contains("LOG_RETENTION_DAYS");
        await Assert.That(BackupTests.Snapshot(folder)).IsEqualTo(before);
    }

    private static void WriteState(string folder, TimeSpan age) => File.WriteAllText(Path.Combine(folder, ".app-logs-state"),
        $"format=1\nlast={(DateTimeOffset.UtcNow - age).ToUnixTimeSeconds()}\n");

    [Test]
    public async Task RecentExport_PassesTheCheck()
    {
        var (stack, _, environment) = await ArrangeAsync();
        await ExportAsync(stack, environment);

        var check = await stack.OpsAsync(environment, "logs-check");

        await Assert.That(check.Code).IsEqualTo(0);
        await Assert.That(check.Output).Contains("Minuten");
    }

    [Test]
    [Arguments("old", 1, "überfällig")]
    [Arguments("none", 1, "noch keine")]
    [Arguments("broken", 1, "noch keine")]
    [Arguments("future", 1, "Zukunft")]
    public async Task OverdueExport_FailsTheCheck(string kind, int code, string text)
    {
        var (stack, folder, environment) = await ArrangeAsync();
        if (kind == "old") WriteState(folder, TimeSpan.FromMinutes(121)); // neue Datei, alter Zeitpunkt
        if (kind == "future") WriteState(folder, TimeSpan.FromHours(-2));
        if (kind == "broken") File.WriteAllText(Path.Combine(folder, ".app-logs-state"), "unsinn\n");

        var check = await stack.OpsAsync(environment, "logs-check");

        await Assert.That(check.Code).IsEqualTo(code);
        await Assert.That(check.Output).Contains(text);
    }

    [Test]
    [Arguments("missing")]
    [Arguments("unreadable")]
    [Arguments("state-unreadable")]
    public async Task UncheckableExport_ExitsTwo(string kind)
    {
        var (stack, folder, environment) = await ArrangeAsync();
        WriteState(folder, TimeSpan.Zero);
        if (kind == "missing") environment["LOG_DIR"] = Path.Combine(folder, "gibt-es-nicht");
        if (!OperatingSystem.IsWindows() && kind == "unreadable") File.SetUnixFileMode(folder, UnixFileMode.None);
        if (!OperatingSystem.IsWindows() && kind == "state-unreadable")
            File.SetUnixFileMode(Path.Combine(folder, ".app-logs-state"), UnixFileMode.None);
        try
        {
            await Assert.That((await stack.OpsAsync(environment, "logs-check")).Code).IsEqualTo(2);
        }
        finally
        {
            if (!OperatingSystem.IsWindows())
                File.SetUnixFileMode(folder, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
    }

    private static async Task<string[]> ContainersAsync(Stack stack) =>
        [await stack.ContainerAsync("db"), await stack.ContainerAsync("api"), await stack.ContainerAsync("web")];

    [Test]
    public async Task Update_KeepsEarlierLines()
    {
        var (stack, folder, environment) = await ArrangeAsync();
        var marker = await MarkAsync(stack);
        var before = await ContainersAsync(stack);
        environment["LOG_MAX_SIZE"] = "19m"; // geänderte Einstellung: Compose erstellt die Container neu
        try
        {
            var result = await stack.OpsAsync(environment, "update");

            await Assert.That(result.Code).IsEqualTo(0);
            await Assert.That(await ContainersAsync(stack)).IsNotEquivalentTo(before);
            await Assert.That(Saved(folder)).Contains(marker);
            using var visitor = new Visitor(stack);
            await Assert.That((await visitor.GetAsync("/api/auth/antiforgery")).StatusCode).IsEqualTo(HttpStatusCode.NoContent);
        }
        finally { await stack.UpAsync(); }
    }

    [Test]
    public async Task FailedExport_PreventsTheUpdate()
    {
        var (stack, folder, environment) = await ArrangeAsync();
        var before = await ContainersAsync(stack);
        environment["LOG_MAX_SIZE"] = "18m";
        environment["LOG_DIR"] = Path.Combine(folder, "gibt-es-nicht");

        var result = await stack.OpsAsync(environment, "update");

        await Assert.That(result.Code).IsNotEqualTo(0);
        await Assert.That(result.Output).Contains("Nicht aktualisiert");
        await Assert.That(await ContainersAsync(stack)).IsEquivalentTo(before);
    }

    [Test]
    public async Task FirstSetup_StartsTheApplication()
    {
        await Stack.GetAsync(); // die Images sind gebaut
        var stack = Stack.Separate("first", "172.31.209");
        try
        {
            await stack.DownAsync();

            var result = await stack.OpsAsync(null, "update");

            await Assert.That(result.Code).IsEqualTo(0);
            using var visitor = new Visitor(stack);
            await Assert.That((await visitor.GetAsync("/api/auth/antiforgery")).StatusCode).IsEqualTo(HttpStatusCode.NoContent);
        }
        finally { await stack.DisposeAsync(); }
    }
}
