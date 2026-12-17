using App.Application.Features.Account;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace App.Api.Tests;

public class AccountDeletionServiceTests
{
    private static IConfiguration Config(string? interval) => new ConfigurationBuilder()
        .AddInMemoryCollection(interval is null ? [] : [new("Deletion:Interval", interval)]).Build();

    [Test]
    public async Task Interval_DefaultsToOneHour_AndAllowsOnlyShorterOnes()
    {
        await Assert.That(DeletionInterval.From(Config(null))).IsEqualTo(TimeSpan.FromHours(1));
        await Assert.That(DeletionInterval.From(Config("00:00:01"))).IsEqualTo(TimeSpan.FromSeconds(1));
        await Assert.That(DeletionInterval.From(Config("01:00:00"))).IsEqualTo(TimeSpan.FromHours(1));
    }

    [Test]
    [Arguments("00:00:00")]
    [Arguments("-00:01:00")]
    [Arguments("01:00:01")]
    [Arguments("1.00:00:00")]
    public async Task Interval_OutsideTheAllowedRange_IsRefused(string value) =>
        await Assert.That(() => DeletionInterval.From(Config(value))).Throws<InvalidOperationException>();

    // "Log enthält keine Adresse": Das Ergebnis eines Laufs trägt nur Kennungen und Fehlerarten.
    [Test]
    public async Task Log_NamesOnlyTheIdentifier_NeverAnAddress()
    {
        var logger = new ListLogger();
        var run = new DeletionRun(["id-1"], ["id-3"], [("id-2", nameof(InvalidOperationException))]);

        DeletionLog.Write(logger, run);

        await Assert.That(logger.Lines).Count().IsEqualTo(3);
        await Assert.That(logger.Lines.Any(l => l.Contains("Konto gelöscht: id-1"))).IsTrue();
        await Assert.That(logger.Lines.Any(l => l.Contains("id-2") && l.Contains(nameof(InvalidOperationException)))).IsTrue();
        await Assert.That(logger.Lines.Any(l => l.Contains('@'))).IsFalse();
    }

    private sealed class ListLogger : ILogger
    {
        public List<string> Lines { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter) => Lines.Add(formatter(state, exception));
    }
}
