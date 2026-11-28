using System.Net;
using System.Net.Http.Json;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;

namespace App.Deployment.Tests;

/// <summary>
/// Wie ein Browser im internen Netz: ruft app.test über HTTPS auf und vertraut genau der Test-Zertifizierungsstelle.
/// Die Namensauflösung ersetzt eine Verbindung zu 127.0.0.1; an der Datei "hosts" ändert sich nichts.
/// </summary>
public sealed class Visitor : IDisposable
{
    public const string Password = "ein-langes-passwort";

    private readonly Stack _stack;
    private readonly CookieContainer _cookies = new();
    private readonly HttpClient _http;

    public Visitor(Stack stack)
    {
        _stack = stack;
        var policy = new X509ChainPolicy
        {
            TrustMode = X509ChainTrustMode.CustomRootTrust,
            // Wie die Vorgabe von HttpClient; die Test-Stelle hat keine Sperrlisten.
            RevocationMode = X509RevocationMode.NoCheck,
        };
        policy.CustomTrustStore.Add(stack.Authority.Certificate);
        var handler = new SocketsHttpHandler
        {
            CookieContainer = _cookies, AllowAutoRedirect = false,
            SslOptions = new SslClientAuthenticationOptions { CertificateChainPolicy = policy },
            ConnectCallback = async (context, ct) =>
            {
                var socket = new Socket(SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
                await socket.ConnectAsync(IPAddress.Loopback, context.DnsEndPoint.Port, ct);
                return new NetworkStream(socket, ownsSocket: true);
            },
        };
        _http = new HttpClient(handler) { BaseAddress = new Uri(stack.PublicUrl) };
    }

    /// <summary>Die Werte aller Cookies dieses Besuchers; sie gehören in kein Protokoll.</summary>
    public IReadOnlyList<string> CookieValues() => [.. _cookies.GetAllCookies().Select(c => c.Value)];

    public static string NewAddress() => $"deploy-{Guid.NewGuid():N}@example.test";

    public Task<HttpResponseMessage> GetAsync(string path) => PatientlyAsync(() => _http.GetAsync(path));

    public Task<HttpResponseMessage> PostAsync(string path, object body) => PatientlyAsync(() => PostOnceAsync(path, body));

    /// <summary>Ohne Warten auf das Rate Limit, mit zusätzlichen Headern.</summary>
    public async Task<HttpResponseMessage> PostOnceAsync(
        string path, object body, IReadOnlyDictionary<string, string>? headers = null)
    {
        var token = await PatientlyAsync(() => _http.GetAsync("/api/auth/antiforgery"));
        token.EnsureSuccessStatusCode();
        using var request = new HttpRequestMessage(HttpMethod.Post, path) { Content = JsonContent.Create(body) };
        request.Headers.Add("X-XSRF-TOKEN",
            Uri.UnescapeDataString(_cookies.GetCookies(new Uri(_stack.PublicUrl))["XSRF-TOKEN"]!.Value));
        foreach (var (name, value) in headers ?? new Dictionary<string, string>()) request.Headers.Add(name, value);
        return await _http.SendAsync(request);
    }

    // Außerhalb der Entwicklung lässt sich das Limit nicht erhöhen; die Tests warten wie Menschen. 502 kommt kurz
    // vor, solange der Eingang eine neu erstellte API noch nicht gefunden hat.
    private static async Task<HttpResponseMessage> PatientlyAsync(Func<Task<HttpResponseMessage>> send)
    {
        for (var attempt = 0; ; attempt++)
        {
            var response = await send();
            if (attempt >= 10 || response.StatusCode is not (HttpStatusCode.TooManyRequests or HttpStatusCode.BadGateway))
                return response;
            await Task.Delay(TimeSpan.FromSeconds(response.StatusCode == HttpStatusCode.BadGateway ? 2 : 11));
        }
    }

    public async Task RegisterAsync(string address) => (await PostAsync("/api/auth/register",
        new { email = address, password = Password, language = "de", theme = "system" })).EnsureSuccessStatusCode();

    public async Task CreateAccountAsync(string address)
    {
        await RegisterAsync(address);
        var (accountId, token) = await _stack.Mail.ConfirmationAsync(address);
        (await PostAsync("/api/auth/confirm-email", new { accountId, token, password = Password }))
            .EnsureSuccessStatusCode();
    }

    public Task<HttpResponseMessage> SignInAsync(string address) =>
        PostAsync("/api/auth/login", new { email = address, password = Password });

    public static async Task<JsonElement> JsonAsync(HttpResponseMessage response)
    {
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }

    public void Dispose() => _http.Dispose();
}
