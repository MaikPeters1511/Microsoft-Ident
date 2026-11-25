namespace App.Application.Features;

public static class AccountIdInput
{
    /// <summary>Kennungen aus Anfragen: PostgreSQL nimmt zum Beispiel keine Nullzeichen an.</summary>
    public static bool IsPlausible(string? id) => id is { Length: > 0 and <= 64 } && !id.Any(char.IsControl);
}
