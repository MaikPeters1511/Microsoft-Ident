using System.Text.RegularExpressions;

namespace App.Specs.Support;

public static partial class AccountFixture
{
    public const string Password = "ein-langes-passwort";
    public const string ConfirmationSubject = "Bitte bestätige dein Konto";

    public static string NewAddress() => $"spec-{Guid.NewGuid():N}@example.test";

    public static async Task CreateUnconfirmedAsync(ApiClient api, string address)
    {
        var response = await api.PostAsync("/api/auth/register",
            new { email = address, password = Password, language = "de", theme = "system" });
        response.EnsureSuccessStatusCode();
        await Mailbox.WaitForAsync(address, ConfirmationSubject);
    }

    public static async Task CreateConfirmedAsync(ApiClient api, string address)
    {
        await CreateUnconfirmedAsync(api, address);
        var (accountId, token) = await LinkAsync(address, ConfirmationSubject, "confirm-email");
        var response = await api.PostAsync("/api/auth/confirm-email", new { accountId, token, password = Password });
        response.EnsureSuccessStatusCode();
    }

    /// <summary>Liest accountId und token aus dem Link der jüngsten passenden Nachricht.</summary>
    public static async Task<(string AccountId, string Token)> LinkAsync(string address, string subject, string page)
    {
        var mail = (await Mailbox.WaitForAsync(address, subject)).First();
        var match = LinkPattern().Match(await Mailbox.TextAsync(mail.ID));
        if (!match.Success || match.Groups["page"].Value != page)
            throw new InvalidOperationException($"Kein Link auf /{page} in \"{subject}\".");
        return (Uri.UnescapeDataString(match.Groups["id"].Value), Uri.UnescapeDataString(match.Groups["token"].Value));
    }

    [GeneratedRegex(@"https://localhost:4200/(?<page>[a-z-]+)\?accountId=(?<id>[^&\s]+)&token=(?<token>\S+)")]
    private static partial Regex LinkPattern();
}
