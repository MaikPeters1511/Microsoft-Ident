using App.Application.Abstractions;
using App.Domain.Accounts;

namespace App.Application.Tests;

internal sealed class FakeUnknownSignIns(FakeAccounts accounts) : IUnknownSignInStore
{
    private readonly SemaphoreSlim _exclusive = new(1, 1);
    private readonly Dictionary<string, FailureState> _states = new(StringComparer.OrdinalIgnoreCase);

    public int Accesses { get; private set; }

    public TimeSpan TimeUnderLock { get; private set; }

    private int _hashesUnderLock;

    /// <summary>Passwort-Hashes, die unter der Sperre berechnet wurden.</summary>
    public int HashesUnderLock => _hashesUnderLock;

    public async Task<T> ExclusiveAsync<T>(EmailAddress email, Func<Task<T>> action)
    {
        await _exclusive.WaitAsync();
        try
        {
            Accesses++;
            // Gilt nur für diesen Aufrufweg. Ein gemeinsamer Zähler zählte Hashes mit, die andere Versuche
            // gleichzeitig außerhalb der Sperre berechnen.
            accounts.OnHashInThisFlow.Value = () => Interlocked.Increment(ref _hashesUnderLock);
            await Task.Yield(); // ohne Sperre liefen sich parallele Versuche hier in die Quere
            var started = System.Diagnostics.Stopwatch.GetTimestamp();
            var result = await action();
            TimeUnderLock = System.Diagnostics.Stopwatch.GetElapsedTime(started);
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
