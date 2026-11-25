namespace App.Domain.Accounts;

public sealed record PasskeyName
{
    public const int MaxLength = 50;
    public string Value { get; }

    private PasskeyName(string value) => Value = value;

    public static bool TryCreate(string? input, out PasskeyName name)
    {
        name = null!;
        // Gleiche Zeichenregeln wie beim Anzeigenamen, aber nicht leer.
        if (!DisplayName.TryCreate(input, out var checkedName) || checkedName.Value is null) return false;
        name = new PasskeyName(checkedName.Value);
        return true;
    }
}
