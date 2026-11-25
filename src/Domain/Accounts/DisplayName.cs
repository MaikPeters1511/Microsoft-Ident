using System.Globalization;

namespace App.Domain.Accounts;

public sealed record DisplayName
{
    public const int MaxLength = 50;

    /// <summary>null: kein Anzeigename.</summary>
    public string? Value { get; }

    private DisplayName(string? value) => Value = value;

    public static bool TryCreate(string? input, out DisplayName name)
    {
        var text = input?.Trim();
        name = new DisplayName(string.IsNullOrEmpty(text) ? null : text);
        // Steuer- und Formatzeichen (z.B. Bidi-Overrides) könnten Anzeigen in der Administration verfälschen.
        return text is null || (text.Length <= MaxLength && !text.Any(c =>
            char.IsControl(c) || char.GetUnicodeCategory(c) == UnicodeCategory.Format));
    }
}
