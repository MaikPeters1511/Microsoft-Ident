using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace App.Deployment.Tests;

public sealed class Mailpit(int port)
{
    private readonly HttpClient _http = new() { BaseAddress = new Uri($"http://127.0.0.1:{port}") };

    private async Task<List<string>> IdsForAsync(string address)
    {
        var listing = await _http.GetFromJsonAsync<JsonElement>("/api/v1/messages?limit=500");
        return [.. listing.GetProperty("messages").EnumerateArray()
            .Where(m => m.GetProperty("To").EnumerateArray()
                .Any(t => string.Equals(t.GetProperty("Address").GetString(), address, StringComparison.OrdinalIgnoreCase)))
            .Select(m => m.GetProperty("ID").GetString()!)];
    }

    public async Task<bool> ReceivesAsync(string address, TimeSpan within)
    {
        var deadline = DateTime.UtcNow + within;
        while (DateTime.UtcNow < deadline)
        {
            if ((await IdsForAsync(address)).Count > 0) return true;
            await Task.Delay(250);
        }
        return false;
    }

    public async Task<(string AccountId, string Token)> ConfirmationAsync(string address)
    {
        if (!await ReceivesAsync(address, TimeSpan.FromSeconds(30)))
            throw new TimeoutException($"Keine Nachricht an {address}.");
        var id = (await IdsForAsync(address))[0];
        var message = await _http.GetFromJsonAsync<JsonElement>($"/api/v1/message/{id}");
        var match = Regex.Match(message.GetProperty("Text").GetString()!,
            @"/confirm-email\?accountId=(?<id>[^&\s]+)&token=(?<token>\S+)");
        if (!match.Success) throw new InvalidOperationException("Kein Bestätigungslink in der Nachricht.");
        return (Uri.UnescapeDataString(match.Groups["id"].Value), Uri.UnescapeDataString(match.Groups["token"].Value));
    }
}
