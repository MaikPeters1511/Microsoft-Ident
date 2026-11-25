namespace App.Application.Features.Passkeys;

internal static class PasskeyInput
{
    private const int MaxLength = 32_768; // echte Antworten sind wenige Kilobyte groß

    public static bool IsPlausible(string? credentialJson) => credentialJson is { Length: > 0 and <= MaxLength };
}
