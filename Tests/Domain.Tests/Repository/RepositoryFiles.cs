namespace App.Domain.Tests.Repository;

/// <summary>Zugriff auf Dateien des Repositorys für Regeltests.</summary>
internal static class RepositoryFiles
{
    public static string Root { get; } = FindRoot();

    public static string Read(string relative) => File.ReadAllText(Path.Combine(Root, relative));

    private static string FindRoot()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
            if (File.Exists(Path.Combine(directory.FullName, "App.slnx"))) return directory.FullName;
        throw new InvalidOperationException("App.slnx nicht gefunden.");
    }
}
