using App.Application.Abstractions;
using App.Domain.Accounts;

namespace App.Application.Tests;

internal sealed class FakePasskeys : IPasskeyService
{
    private readonly List<PasskeyInfo> _items = [];
    private int _next;

    public int Verifications;
    public Action? OnChanged { get; set; }
    public string? AssertionAccount { get; set; }
    public IReadOnlyList<string> Names => [.. _items.Select(p => p.Name)];
    public string IdOf(string name) => _items.Single(p => p.Name == name).Id;

    public void Seed(params string[] names)
    {
        foreach (var name in names) _items.Add(new($"id-{++_next}", name, DateTimeOffset.UnixEpoch));
    }

    public Task<string> CreationOptionsAsync(string accountId) => Task.FromResult("{}");
    public Task<string> RequestOptionsAsync() => Task.FromResult("{}");

    public async Task<VerifiedPasskey?> VerifyRegistrationAsync(string accountId, string credentialJson)
    {
        Interlocked.Increment(ref Verifications);
        await Task.Yield();
        return credentialJson == "gueltig" ? new VerifiedPasskey(new object()) : null;
    }

    public Task AddAsync(string accountId, VerifiedPasskey passkey, PasskeyName name)
    {
        Seed(name.Value);
        return Task.CompletedTask;
    }

    public Task<VerifiedSignIn?> VerifyAssertionAsync(string credentialJson)
    {
        Interlocked.Increment(ref Verifications);
        return Task.FromResult(credentialJson == "gueltig" && AssertionAccount is { } id
            ? new VerifiedSignIn(id, "geprueft") : null);
    }

    public Task<IReadOnlyList<PasskeyInfo>> ListAsync(string accountId) =>
        Task.FromResult<IReadOnlyList<PasskeyInfo>>([.. _items]);

    public Task<bool> RenameAsync(string accountId, string passkeyId, PasskeyName name)
    {
        var index = _items.FindIndex(p => p.Id == passkeyId);
        if (index < 0) return Task.FromResult(false);
        _items[index] = _items[index] with { Name = name.Value };
        return Task.FromResult(true);
    }

    public Task<bool> RemoveAsync(string accountId, string passkeyId)
    {
        var removed = _items.RemoveAll(p => p.Id == passkeyId) > 0;
        OnChanged?.Invoke();
        return Task.FromResult(removed);
    }
}
