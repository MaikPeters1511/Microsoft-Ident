using System.Diagnostics;

namespace App.Deployment.Tests;

public record CommandResult(int Code, string Output);

public static class Docker
{
    public static readonly string Root = FindRoot();

    private static string FindRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "App.slnx")))
            directory = directory.Parent;
        return directory?.FullName ?? throw new InvalidOperationException("Repository nicht gefunden.");
    }

    public static Task<CommandResult> RunAsync(
        IEnumerable<string> arguments, IReadOnlyDictionary<string, string>? environment = null, int minutes = 10) =>
        StartAsync("docker", arguments, environment, minutes);

    public static Task<CommandResult> RunScriptAsync(
        IEnumerable<string> arguments, IReadOnlyDictionary<string, string>? environment = null) =>
        StartAsync("bash", arguments, environment, 10);

    private static async Task<CommandResult> StartAsync(
        string file, IEnumerable<string> arguments, IReadOnlyDictionary<string, string>? environment, int minutes)
    {
        var start = new ProcessStartInfo(file)
        {
            WorkingDirectory = Root, RedirectStandardOutput = true, RedirectStandardError = true,
        };
        foreach (var argument in arguments) start.ArgumentList.Add(argument);
        foreach (var (key, value) in environment ?? new Dictionary<string, string>()) start.Environment[key] = value;
        using var process = Process.Start(start) ?? throw new InvalidOperationException($"{file} nicht gestartet.");
        var output = process.StandardOutput.ReadToEndAsync();
        var error = process.StandardError.ReadToEndAsync();
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(minutes));
        await process.WaitForExitAsync(deadline.Token);
        return new(process.ExitCode, await output + await error);
    }
}
