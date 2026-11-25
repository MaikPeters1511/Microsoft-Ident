namespace App.Domain.Accounts;

public sealed record Language
{
    public static readonly Language German = new("de");
    public static readonly Language English = new("en");
    public string Code { get; }
    private Language(string code) => Code = code;

    public static Language From(string? code) =>
        code?.StartsWith("en", StringComparison.OrdinalIgnoreCase) == true ? English : German;
}
