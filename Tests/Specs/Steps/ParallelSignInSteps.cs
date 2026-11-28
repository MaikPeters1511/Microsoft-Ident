using System.Collections.Concurrent;
using App.Application.Abstractions;
using App.Application.Features.Mail;
using App.Application.Features.Session;
using App.Infrastructure;
using App.Infrastructure.Identity;
using App.Specs.Support;
using Aspire.Hosting.Testing;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Reqnroll;

namespace App.Specs.Steps;

/// <summary>
/// Führt den echten Anwendungsfall parallel gegen die echte PostgreSQL-Datenbank aus, jede Anfrage
/// mit eigenem Scope wie in der API. Nur so lässt sich zählen, wie viele Passwörter geprüft werden.
/// </summary>
[Binding]
public sealed class ParallelSignInSteps(SessionSteps account)
{
    private readonly RecordingOutbox _outbox = new();
    private int _checkedPasswords;
    private int _denied;

    [When("18 falsche Passwörter gleichzeitig für dieses Konto eingehen")]
    public async Task WhenManyWrongPasswordsArriveAtOnce()
    {
        var app = await AppUnderTest.GetAsync();
        var connection = await app.GetConnectionStringAsync("appdb");
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IDataProtectionProvider>(new EphemeralDataProtectionProvider());
        services.AddDbContext<AppDbContext>(options => options.UseNpgsql(connection));
        services.AddAccountIdentity().AddEntityFrameworkStores<AppDbContext>();
        services.AddScoped<AccountDirectory>();
        services.AddScoped<CredentialService>();
        await using var provider = services.BuildServiceProvider();

        var start = new TaskCompletionSource();
        var attempts = Enumerable.Range(0, 18).Select(async i =>
        {
            await start.Task;
            using var scope = provider.CreateScope();
            var credentials = new CountingCredentials(
                scope.ServiceProvider.GetRequiredService<CredentialService>(),
                () => Interlocked.Increment(ref _checkedPasswords));
            var outcome = await SignInWithPasswordHandler.Handle(
                new(account.Address, $"falsch-geraten-{i:00}"),
                scope.ServiceProvider.GetRequiredService<AccountDirectory>(), credentials, _outbox,
                null!, // wird bei einem vorhandenen Konto nicht benutzt
                new AttemptSlot(TimeSpan.Zero, TimeProvider.System));
            if (outcome is SignInDenied) Interlocked.Increment(ref _denied);
        }).ToArray();
        start.SetResult();
        await Task.WhenAll(attempts);
    }

    [Then("werden höchstens 5 davon geprüft")]
    public async Task ThenAtMostFiveAreChecked()
    {
        await Assert.That(_denied).IsEqualTo(18);
        await Assert.That(_checkedPasswords).IsEqualTo(5);
    }

    [Then("der Inhaber wird genau einmal über die Sperre informiert")]
    public async Task ThenOneLockoutMail() =>
        await Assert.That(_outbox.Sent.Count(m => m.Kind == AccountMailKind.LockedOut)).IsEqualTo(1);

    private sealed class RecordingOutbox : IMailOutbox
    {
        public ConcurrentQueue<AccountMail> Sent { get; } = new();

        public Task DeferAsync(AccountMail mail) => QueueAsync(mail);

        public Task QueueAsync(AccountMail mail)
        {
            Sent.Enqueue(mail);
            return Task.CompletedTask;
        }
    }

    private sealed class CountingCredentials(ICredentialService inner, Action onCheck) : ICredentialService
    {
        public Task<T> ExclusiveAsync<T>(AccountRef account, Func<Task<T>> action) => inner.ExclusiveAsync(account, action);
        public Task<bool> IsLockedAsync(AccountRef account) => inner.IsLockedAsync(account);

        public Task<bool> CheckPasswordAsync(AccountRef account, string password)
        {
            onCheck();
            return inner.CheckPasswordAsync(account, password);
        }

        public Task<bool> RegisterFailureAsync(AccountRef account) => inner.RegisterFailureAsync(account);
        public Task ResetFailuresAsync(AccountRef account) => inner.ResetFailuresAsync(account);
        public Task<string> CreatePasswordResetTokenAsync(AccountRef account) => inner.CreatePasswordResetTokenAsync(account);
        public Task<PasswordResetOutcome> ResetPasswordAsync(string accountId, string token, string newPassword) =>
            inner.ResetPasswordAsync(accountId, token, newPassword);
    }
}
