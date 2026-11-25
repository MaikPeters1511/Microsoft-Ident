using App.Application.Abstractions;
using App.Domain.Accounts;

namespace App.Application.Tests;

internal sealed class FakeAdministration : IAdministrationStore
{
    public sealed class Account
    {
        public bool Confirmed = true;
        public bool IsAdministrator;
        public bool Blocked;
        public bool TwoFactor;
        public bool LockedOut;
    }

    private readonly SemaphoreSlim _gate = new(1, 1);
    private bool _inside;

    public Dictionary<string, Account> Accounts { get; } = [];
    public List<(string? Actor, string Target, AdminAction Action)> Records { get; } = [];
    public (string Search, int Page, int PageSize) LastSearch { get; private set; }

    public Account Add(string id, Action<Account>? configure = null)
    {
        var account = new Account();
        configure?.Invoke(account);
        return Accounts[id] = account;
    }

    public Task<AccountPage> SearchAsync(string search, int page, int pageSize)
    {
        LastSearch = (search, page, pageSize);
        return Task.FromResult(new AccountPage([], page, pageSize, 0));
    }

    public Task<AccountDetails?> FindAsync(string id) => Task.FromResult(
        !Accounts.TryGetValue(id, out var a) ? null : new AccountDetails(id, id, null, a.Confirmed,
            AccountRoles.For(a.IsAdministrator), a.TwoFactor, 0,
            a.Blocked ? DateTimeOffset.UnixEpoch : null, a.LockedOut ? DateTimeOffset.MaxValue : null));

    public async Task<bool> IsActiveAdministratorAsync(string id)
    {
        await Task.Yield();
        return Accounts.TryGetValue(id, out var a) && a is { IsAdministrator: true, Confirmed: true, Blocked: false };
    }

    public Task<bool> HasAdministratorAsync() => Task.FromResult(Accounts.Values.Any(a => a.IsAdministrator));

    public async Task<T> ExclusiveAsync<T>(string? targetId, Func<Task<T>> action)
    {
        await _gate.WaitAsync();
        _inside = true;
        try { return await action(); }
        finally { _inside = false; _gate.Release(); }
    }

    // Änderungen ohne Sperre sind ein Fehler im Handler.
    private Account Change(string id) => _inside
        ? Accounts[id]
        : throw new InvalidOperationException("Änderung außerhalb von ExclusiveAsync.");

    public Task GrantAdministratorAsync(string id) { Change(id).IsAdministrator = true; return Task.CompletedTask; }
    public Task RevokeAdministratorAsync(string id) { Change(id).IsAdministrator = false; return Task.CompletedTask; }
    public Task BlockAsync(string id) { Change(id).Blocked = true; return Task.CompletedTask; }

    public Task UnblockAsync(string id)
    {
        var account = Change(id);
        account.Blocked = account.LockedOut = false;
        return Task.CompletedTask;
    }

    public Task RecordAsync(string? actorId, string targetId, AdminAction action)
    {
        if (!_inside) throw new InvalidOperationException("Protokoll außerhalb von ExclusiveAsync.");
        Records.Add((actorId, targetId, action));
        return Task.CompletedTask;
    }
}
