namespace App.Domain.Accounts;

/// <summary>Ein Code aus der Authenticator-App.</summary>
public static class AuthenticatorCode
{
    private const int Length = 6;

    /// <summary>
    /// Genau sechs ASCII-Ziffern, Leerzeichen und Bindestriche ausgenommen. Identity liest den Code als Zahl;
    /// ohne diese Strenge hätte derselbe Wert viele Schreibweisen und die Einmal-Verwendung wäre umgehbar.
    /// </summary>
    public static bool TryNormalize(string? input, out string code)
    {
        code = (input ?? "").Replace(" ", "").Replace("-", "");
        return code.Length == Length && code.All(char.IsAsciiDigit);
    }
}
