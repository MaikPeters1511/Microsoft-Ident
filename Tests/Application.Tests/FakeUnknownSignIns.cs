using App.Application.Abstractions;
using App.Domain.Accounts;

namespace App.Application.Tests;

internal sealed class FakeUnknownSignIns(FakeAccounts accounts) : IUnknownSignInStore
{
    private readonly SemaphoreSlim _exclusive = new(1, 1);
    private readonly Dictionary<string, FailureState> _states = new(StringComparer.OrdinalIgnoreCase);

    public int Accesses { get; private set; }

    /// <summary>Passwort-Hashes, die unter der Sperre berechnet wurden.</summary>
    public int HashesUnderLock { get; private set; }

    public async Task<T> ExclusiveAsync<T>(EmailAddress email, Func<Task<T>> action)
    {
        await _exclusive.WaitAsync();
        try
        {
            Accesses++;
            var before = accounts.HashSpent;
            await Task.Yield(); // ohne Sperre liefen sich parallele Versuche hier in die Quere
            var result = await action();
            HashesUnderLock += accounts.HashSpent - before;
            return result;
        }
        finally { _exclusive.Release(); }
    }

    public Task<bool> IsLockedAsync(EmailAddress email) =>
        Task.FromResult(_states.GetValueOrDefault(email.Value).IsLocked(DateTimeOffset.UnixEpoch));

    public Task RegisterFailureAsync(EmailAddress email)
    {
        _states[email.Value] = _states.GetValueOrDefault(email.Value)
            .AfterFailure(5, TimeSpan.FromMinutes(15), DateTimeOffset.UnixEpoch);
        return Task.CompletedTask;
    }
}
