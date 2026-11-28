using App.Infrastructure.Delivery;
using App.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace App.Infrastructure.Tests;

public class RegistrationFailuresTests
{
    private static RegistrationFailures Create(out ServiceProvider provider)
    {
        var services = new ServiceCollection().AddLogging();
        services.AddDbContext<AppDbContext>(o => o.UseNpgsql("Host=127.0.0.1;Port=1;Database=x;Username=x;Timeout=1"));
        services.AddAccountIdentity();
        provider = services.BuildServiceProvider();
        return new(provider.GetRequiredService<IServiceScopeFactory>(), TimeProvider.System,
            NullLogger<RegistrationFailures>.Instance);
    }

    // Häufigste Ursache ist eine nicht erreichbare Datenbank: Der Vermerk muss warten können.
    [Test]
    public async Task WithoutDatabase_TheRecordWaits()
    {
        var failures = Create(out var provider);
        await using var _ = provider;
        failures.Add(new TimeoutException("a@example.test"));

        await Assert.That(() => failures.FlushAsync(CancellationToken.None)).ThrowsException();
        await Assert.That(failures.Pending).IsEqualTo(1);
    }

    [Test]
    public async Task WaitingRecords_AreLimited()
    {
        var failures = Create(out var provider);
        await using var _ = provider;

        for (var i = 0; i < 1500; i++) failures.Add(new TimeoutException());

        await Assert.That(failures.Pending).IsEqualTo(1000);
    }
}
