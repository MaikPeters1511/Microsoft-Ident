using App.Application.Abstractions;
using App.Application.Features.Mail;
using App.Domain.Accounts;

namespace App.Application.Tests;

internal sealed class FakeAccounts : IAccountDirectory
{
    private readonly Dictionary<string, AccountRef> _accounts = new(StringComparer.OrdinalIgnoreCase);

    public int Count => _accounts.Count;
    public int HashSpent { get; private set; }

    public void MarkConfirmed(string email) => _accounts[email] = _accounts[email] with { Confirmed = true };

    public Task<IReadOnlyList<string>> ValidatePasswordAsync(string password) =>
        Task.FromResult<IReadOnlyList<string>>(password.Length < 12 ? ["password.tooShort"] : []);

    public Task<AccountRef?> FindByEmailAsync(EmailAddress email) =>
        Task.FromResult(_accounts.GetValueOrDefault(email.Value));

    public Task<AccountRef?> TryCreateAsync(NewAccount account)
    {
        var created = new AccountRef(account.Email.Value, account.Email.Value, account.Language, Confirmed: false);
        return Task.FromResult(_accounts.TryAdd(created.Email, created) ? created : null);
    }

    public Task<string> CreateConfirmationTokenAsync(AccountRef account) => Task.FromResult("tok");

    public Task<bool> ConfirmAsync(string accountId, string token) => Task.FromResult(token == "tok");

    public void SpendPasswordHashTime(string password) => HashSpent++;
}

internal sealed class RecordingOutbox : IMailOutbox
{
    public List<AccountMail> Sent { get; } = [];

    public Task QueueAsync(AccountMail mail)
    {
        Sent.Add(mail);
        return Task.CompletedTask;
    }
}
