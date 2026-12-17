using App.Application.Abstractions;
using App.Application.Features.Mail;
using App.Application.Features.Registration;
using App.Application.Features.Session;
using App.Domain.Accounts;

namespace App.Application.Tests;

internal sealed class FakeAccounts : IAccountDirectory, ICredentialService
{
    private readonly Dictionary<string, string> _passwords = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, int> _failures = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _locked = new(StringComparer.OrdinalIgnoreCase);

    public void Add(string email, string password, bool confirmed)
    {
        _accounts[email] = new AccountRef(email, email, Language.German, confirmed);
        _passwords[email] = password;
    }

    private readonly SemaphoreSlim _exclusive = new(1, 1);

    /// <summary>Stellt eine Änderung nach, die zwischen Nachschlagen und Kontosperre wirksam wird.</summary>
    public Action? OnExclusive { get; set; }

    public async Task<T> ExclusiveAsync<T>(AccountRef account, Func<Task<T>> action)
    {
        await _exclusive.WaitAsync();
        try
        {
            OnExclusive?.Invoke();
            var started = System.Diagnostics.Stopwatch.GetTimestamp();
            var result = await action();
            TimeUnderLock = System.Diagnostics.Stopwatch.GetElapsedTime(started);
            return result;
        }
        finally { _exclusive.Release(); }
    }

    /// <summary>Wie lange die zuletzt ausgeführte Aktion die Kontosperre hielt.</summary>
    public TimeSpan TimeUnderLock { get; private set; }

    public bool HasTwoFactor(string id) => _accounts[id].TwoFactorEnabled;

    public void SetTwoFactor(string id, bool enabled) => _accounts[id] = _accounts[id] with { TwoFactorEnabled = enabled };

    public void SetPassword(string id, string password) => _passwords[id] = password;

    public void SetDeletionDue(string id, DateTimeOffset due) => _accounts[id] = _accounts[id] with { DeletionDueAt = due };

    public void SetBlocked(string id) => _accounts[id] = _accounts[id] with { Blocked = true };

    public void SetStamp(string id, string stamp) => _accounts[id] = _accounts[id] with { Stamp = stamp };

    public int Failures(string email) => _failures.GetValueOrDefault(email);

    public string PasswordOf(string email) => _passwords[email];

    public Task<bool> IsLockedAsync(AccountRef account) => Task.FromResult(_locked.Contains(account.Id));

    public Task<bool> CheckPasswordAsync(AccountRef account, string password) =>
        Task.FromResult(_passwords.GetValueOrDefault(account.Id) == password);

    public Task<bool> RegisterFailureAsync(AccountRef account)
    {
        _failures[account.Id] = Failures(account.Id) + 1;
        return Task.FromResult(_failures[account.Id] >= 5 && _locked.Add(account.Id));
    }

    public Task ResetFailuresAsync(AccountRef account)
    {
        _failures[account.Id] = 0;
        return Task.CompletedTask;
    }

    public Task<string> CreatePasswordResetTokenAsync(AccountRef account) => Task.FromResult("reset-tok");

    public Task<PasswordResetOutcome> ResetPasswordAsync(string accountId, string token, string newPassword)
    {
        if (token != "reset-tok" || !_accounts.TryGetValue(accountId, out var account))
            return Task.FromResult(new PasswordResetOutcome(PasswordResetStatus.InvalidLink, null, []));
        if (newPassword.Length < 12)
            return Task.FromResult(new PasswordResetOutcome(PasswordResetStatus.InvalidPassword, null, ["password.tooShort"]));
        _passwords[accountId] = newPassword;
        account = account with { Confirmed = true };
        _accounts[accountId] = account;
        _locked.Remove(accountId);
        return Task.FromResult(new PasswordResetOutcome(PasswordResetStatus.Succeeded, account, []));
    }

    private readonly Dictionary<string, AccountRef> _accounts = new(StringComparer.OrdinalIgnoreCase);

    public int Count => _accounts.Count;

    /// <summary>Zugriffe, deren Dauer davon abhängen kann, ob es ein Konto gibt.</summary>
    public int Lookups { get; private set; }
    private int _hashSpent;
    public int HashSpent => _hashSpent;

    /// <summary>Wird je Hash aufgerufen, aber nur im asynchronen Ablauf, der ihn gesetzt hat.</summary>
    public AsyncLocal<Action?> OnHashInThisFlow { get; } = new();

    public void MarkConfirmed(string email) => _accounts[email] = _accounts[email] with { Confirmed = true };

    public Task<IReadOnlyList<string>> ValidatePasswordAsync(string password) =>
        Task.FromResult<IReadOnlyList<string>>(password.Length < 12 ? ["password.tooShort"] : []);

    public Task<AccountRef?> FindByEmailAsync(EmailAddress email)
    {
        Lookups++;
        return Task.FromResult(_accounts.GetValueOrDefault(email.Value));
    }

    public Task<AccountRef?> TryCreateAsync(NewAccount account)
    {
        Lookups++;
        var created = new AccountRef(account.Email.Value, account.Email.Value, account.Language, Confirmed: false);
        if (!_accounts.TryAdd(created.Email, created)) return Task.FromResult<AccountRef?>(null);
        _passwords[created.Id] = account.Password;
        return Task.FromResult<AccountRef?>(created);
    }

    public Task<string> CreateConfirmationTokenAsync(AccountRef account) => Task.FromResult("tok");

    public Task<AccountRef?> FindByIdAsync(string accountId) => Task.FromResult(_accounts.GetValueOrDefault(accountId));

    public Task<bool> VerifyConfirmationTokenAsync(AccountRef account, string token) => Task.FromResult(token == "tok");

    public Task<bool> ConfirmAsync(string accountId, string token)
    {
        if (token != "tok") return Task.FromResult(false);
        MarkConfirmed(accountId);
        return Task.FromResult(true);
    }

    public void SpendPasswordHashTime(string password)
    {
        Interlocked.Increment(ref _hashSpent);
        OnHashInThisFlow.Value?.Invoke();
    }
}

internal sealed class RecordingOutbox : IMailOutbox
{
    public List<AccountMail> Sent { get; } = [];

    public Task DeferAsync(AccountMail mail) => QueueAsync(mail);

    public Task QueueAsync(AccountMail mail)
    {
        Sent.Add(mail);
        return Task.CompletedTask;
    }
}

internal sealed class RecordingRegistrations : IRegistrationQueue
{
    public List<CompleteRegistration> Items { get; } = [];

    public Task QueueAsync(CompleteRegistration registration)
    {
        Items.Add(registration);
        return Task.CompletedTask;
    }
}

internal static class Slots
{
    /// <summary>Ohne Wartezeit, für alle Tests, die nicht das Zeitfenster selbst prüfen.</summary>
    public static readonly AttemptSlot None = new(TimeSpan.Zero, TimeProvider.System);
}
