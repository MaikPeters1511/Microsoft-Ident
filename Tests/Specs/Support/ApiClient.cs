using System.Net;
using System.Net.Http.Json;

namespace App.Specs.Support;

/// <summary>Verhält sich wie die SPA: gleiche Origin, Cookies, Antiforgery-Header.</summary>
public sealed class ApiClient : IDisposable
{
    private static readonly Uri Origin = new("https://localhost:4200");
    private readonly CookieContainer _cookies = new();
    private readonly HttpClient _http;

    public ApiClient() =>
        _http = new HttpClient(new HttpClientHandler { CookieContainer = _cookies }) { BaseAddress = Origin };

    public Task<HttpResponseMessage> PostAsync(string path, object body) => SendAsync(HttpMethod.Post, path, body);

    public Task<HttpResponseMessage> PutAsync(string path, object body) => SendAsync(HttpMethod.Put, path, body);

    private async Task<HttpResponseMessage> SendAsync(HttpMethod method, string path, object body)
    {
        await AppUnderTest.GetAsync();
        (await _http.GetAsync("/api/auth/antiforgery")).EnsureSuccessStatusCode();
        using var request = new HttpRequestMessage(method, path) { Content = JsonContent.Create(body) };
        request.Headers.Add("X-XSRF-TOKEN", _cookies.GetCookies(Origin)["XSRF-TOKEN"]!.Value);
        return await _http.SendAsync(request);
    }

    public async Task<HttpResponseMessage> GetAsync(string path)
    {
        await AppUnderTest.GetAsync();
        return await _http.GetAsync(path);
    }

    public void Dispose() => _http.Dispose();
}
