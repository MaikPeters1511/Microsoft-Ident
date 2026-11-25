using System.Net.Http.Json;
using System.Text.Json.Serialization;
using Aspire.Hosting.Testing;

namespace App.Specs.Support;

/// <summary>Liest die lokal abgefangenen Nachrichten über die Mailpit-API.</summary>
public static class Mailbox
{
    public record Address([property: JsonPropertyName("Address")] string Value);
    public record Summary(string ID, string Subject, List<Address> To);
    private record Listing(List<Summary> Messages);
    private record Message(string Text);

    private static async Task<HttpClient> ClientAsync() =>
        (await AppUnderTest.GetAsync()).CreateHttpClient("mailpit", "ui");

    public static async Task<IReadOnlyList<Summary>> ForAsync(string address)
    {
        using var http = await ClientAsync();
        var listing = await http.GetFromJsonAsync<Listing>("/api/v1/messages?limit=500");
        return [.. listing!.Messages.Where(m => m.To.Any(t => t.Value.Equals(address, StringComparison.OrdinalIgnoreCase)))];
    }

    /// <summary>Wartet, bis mindestens <paramref name="count"/> Nachrichten mit diesem Betreff vorliegen.</summary>
    public static async Task<IReadOnlyList<Summary>> WaitForAsync(string address, string subject, int count = 1)
    {
        var deadline = DateTime.UtcNow.AddSeconds(20);
        while (true)
        {
            var found = (await ForAsync(address)).Where(m => m.Subject == subject).ToList();
            if (found.Count >= count) return found;
            if (DateTime.UtcNow > deadline)
                throw new TimeoutException($"Erwartet: {count} x \"{subject}\", gefunden: {found.Count}.");
            await Task.Delay(250);
        }
    }

    public static async Task<string> TextAsync(string id)
    {
        using var http = await ClientAsync();
        return (await http.GetFromJsonAsync<Message>($"/api/v1/message/{id}"))!.Text;
    }
}
