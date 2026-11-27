namespace App.Domain.Accounts;

/// <summary>Farben und Formen der Oberfläche; unabhängig von der Darstellung <see cref="Theme"/> (Hell, Dunkel, System).</summary>
public enum ColorTheme { Aurora, Slate, Forest, Sunset, Berry, Contrast }

public static class ColorThemes
{
    // Feste Zuordnung statt Enum.TryParse: Das nähme auch Zahlen und andere Schreibweisen an.
    private static readonly Dictionary<string, ColorTheme> ByCode = new(StringComparer.Ordinal)
    {
        ["aurora"] = ColorTheme.Aurora, ["slate"] = ColorTheme.Slate, ["forest"] = ColorTheme.Forest,
        ["sunset"] = ColorTheme.Sunset, ["berry"] = ColorTheme.Berry, ["contrast"] = ColorTheme.Contrast,
    };

    /// <summary>Nur die festgelegten Codes in Kleinschreibung; Zahlen oder andere Schreibweisen nicht.</summary>
    public static bool TryParse(string? code, out ColorTheme theme) => ByCode.TryGetValue(code ?? "", out theme);

    public static string Code(this ColorTheme theme) => ByCode.First(entry => entry.Value == theme).Key;
}
