using System.Net.Security;
using System.Net.Sockets;
using System.Security.Cryptography.X509Certificates;
using System.Text;

namespace App.Deployment.Tests;

/// <summary>Die Links in den E-Mails tragen ihr Token in der Adresse. Kein Protokoll darf es festhalten.</summary>
[NotInParallel]
public class LogTests
{
    private static string Marker() => $"PROTOKOLLPROBE{Guid.NewGuid():N}";

    /// <summary>Beliebige Anfrage über TLS, auch fehlerhafte. Vertraut nur dem Zertifikat dieser Zusammenstellung.</summary>
    internal static async Task<string> TlsAsync(Stack stack, string request)
    {
        using var expected = X509Certificate2.CreateFromPem(stack.WebCertificate);
        using var client = new TcpClient();
        await client.ConnectAsync(System.Net.IPAddress.Loopback, stack.HttpsPort);
        await using var stream = new SslStream(client.GetStream(), false,
            (_, certificate, _, _) => certificate is not null && certificate.GetCertHashString() == expected.GetCertHashString());
        await stream.AuthenticateAsClientAsync(Stack.Host);
        await stream.WriteAsync(Encoding.ASCII.GetBytes(request));
        using var reader = new StreamReader(stream, Encoding.ASCII);
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        return await reader.ReadToEndAsync(deadline.Token);
    }

    internal static string Request(string method, string target, string host = Stack.Host, string headers = "") =>
        $"{method} {target} HTTP/1.1\r\nHost: {host}\r\n{headers}Connection: close\r\n\r\n";

    private static async Task<string> LogsAsync(Stack stack)
    {
        await Task.Delay(1000);
        return (await stack.ComposeAsync(["logs", "--no-color", "web", "api", "migrate", "db"])).Output;
    }

    /// <summary>Nennt nur die betroffenen Zeilen, damit ein Fehlschlag verständlich bleibt.</summary>
    private static string Leaks(string logs, string marker) =>
        string.Join('\n', logs.Split('\n').Where(l => l.Contains(marker, StringComparison.Ordinal)));

    [Test]
    public async Task LinkTokens_AreNotLogged()
    {
        var stack = await Stack.GetAsync();
        var marker = Marker();
        var reset = $"/reset-password?accountId=konto&token={marker}";

        var page = await TlsAsync(stack, Request("GET", reset));
        await TlsAsync(stack, Request("GET", $"/confirm-email?accountId=konto&token={marker}"));
        await StackTests.RawAsync(stack.HttpPort, Request("GET", reset));
        await StackTests.RawAsync(stack.HttpPort, Request("GET", reset, "fremd.example"));
        await TlsAsync(stack, Request("GET", "/login", headers: $"Referer: {stack.PublicUrl}{reset}\r\n"));
        await StackTests.RawAsync(stack.HttpPort, $"GET {reset} FALSCH\r\nHost: {Stack.Host}\r\n\r\n");
        var logs = await LogsAsync(stack);

        await Assert.That(page).StartsWith("HTTP/1.1 200");
        await Assert.That(Leaks(logs, marker)).IsEqualTo("");
        // Das Protokoll bleibt brauchbar: Pfad und Status stehen weiterhin darin.
        await Assert.That(logs).Contains("\"GET /reset-password HTTP/1.1\" 200");
        await Assert.That(logs).Contains("\"GET /confirm-email HTTP/1.1\" 200");
        await Assert.That(logs).Contains("\"GET /reset-password HTTP/1.1\" 301");
    }

    [Test]
    public async Task LinkTokens_AreNotLogged_WhenTheRequestFails()
    {
        var stack = await Stack.GetAsync();
        var marker = Marker();

        // Ein zu großer Inhalt und eine nicht erlaubte Methode auf den Seiten der Links.
        var tooLarge = await TlsAsync(stack,
            Request("POST", $"/reset-password?accountId=konto&token={marker}", headers: "Content-Length: 100000\r\n"));
        var notAllowed = await TlsAsync(stack,
            Request("POST", $"/confirm-email?accountId=konto&token={marker}", headers: "Content-Length: 0\r\n"));
        var logs = await LogsAsync(stack);

        await Assert.That(tooLarge).StartsWith("HTTP/1.1 413");
        await Assert.That(notAllowed).StartsWith("HTTP/1.1 405");
        await Assert.That(Leaks(logs, marker)).IsEqualTo("");
    }

    // Gedrosselt ist nur, was Tokens tragen kann. Für die API bleiben die Meldungen zur Fehlersuche.
    [Test]
    public async Task UnreachableApi_IsStillReportedByTheEntry()
    {
        var stack = await Stack.GetAsync();
        var since = DateTime.UtcNow.AddSeconds(-1).ToString("yyyy-MM-ddTHH:mm:ssZ");
        try
        {
            await stack.RequireAsync("stop", "api");

            var answer = await TlsAsync(stack, Request("GET", "/api/auth/antiforgery"));
            await Task.Delay(1000);
            var logs = (await stack.ComposeAsync(["logs", "--no-color", "--since", since, "web"])).Output;

            await Assert.That(answer).StartsWith("HTTP/1.1 50");
            // Der Eingang meldet je nach Zeitpunkt, dass er die API nicht auflösen oder nicht verbinden kann.
            await Assert.That(logs.Split('\n')).Contains(l => l.Contains("[error]", StringComparison.Ordinal)
                && l.Contains("GET /api/auth/antiforgery", StringComparison.Ordinal));
        }
        finally { await stack.UpAsync(); }
    }
}
