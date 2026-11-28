using System.Net;
using System.Net.Sockets;
using App.Application.Abstractions;
using App.Infrastructure.Mail;
using MailKit;
using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Hosting.Internal;
using Microsoft.Extensions.Logging.Abstractions;

namespace App.Infrastructure.Tests;

public class MailFailureTests
{
    public static IEnumerable<Func<Exception>> Rejections() =>
    [
        () => new SmtpCommandException(SmtpErrorCode.RecipientNotAccepted, SmtpStatusCode.MailboxUnavailable, "nie"),
        () => new SmtpCommandException(SmtpErrorCode.MessageNotAccepted, SmtpStatusCode.TransactionFailed, "nie"),
    ];

    public static IEnumerable<Func<Exception>> Others() =>
    [
        () => new SocketException(),
        () => new SslHandshakeException("TLS"),
        () => new SmtpCommandException(SmtpErrorCode.RecipientNotAccepted, SmtpStatusCode.MailboxBusy, "später"),
        () => new SmtpCommandException(SmtpErrorCode.SenderNotAccepted, SmtpStatusCode.MailboxUnavailable, "Einstellung"),
        () => new SmtpCommandException(SmtpErrorCode.UnexpectedStatusCode, SmtpStatusCode.TransactionFailed, "Server"),
        () => new MailKit.Security.AuthenticationException("Anmeldung"),
    ];

    [Test]
    [MethodDataSource(nameof(Rejections))]
    public async Task Rejection_OfMessageOrRecipient_IsFinal(Exception failure) =>
        await Assert.That(MailFailures.IsRejection(failure)).IsTrue();

    [Test]
    [MethodDataSource(nameof(Others))]
    public async Task EverythingElse_CanBeRetried(Exception failure) =>
        await Assert.That(MailFailures.IsRejection(failure)).IsFalse();

    private static SmtpMailSender SenderTo(int port) => new(
        new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Smtp:Endpoint"] = $"tcp://127.0.0.1:{port}", ["Smtp:Timeout"] = "00:00:01",
        }).Build(),
        new HostingEnvironment { EnvironmentName = Environments.Development },
        NullLogger<SmtpMailSender>.Instance);

    // Ein Server oder Proxy, der annimmt und dann schweigt: ohne eigene Frist endet das erst als Abbruch.
    [Test]
    public async Task SilentMailServer_FailsTheAttempt()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        using var patience = new CancellationTokenSource(TimeSpan.FromSeconds(8));

        await Assert.That(() => SenderTo(((IPEndPoint)listener.LocalEndpoint).Port)
                .SendAsync("a@example.test", "Betreff", "Text", patience.Token))
            .Throws<TimeoutException>();
    }

    [Test]
    public async Task Cancellation_ByTheCaller_StaysACancellation()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        using var stopping = new CancellationTokenSource(TimeSpan.FromMilliseconds(200));

        await Assert.That(() => SenderTo(((IPEndPoint)listener.LocalEndpoint).Port)
                .SendAsync("a@example.test", "Betreff", "Text", stopping.Token))
            .Throws<OperationCanceledException>();
    }

    [Test]
    public async Task UnreachableMailServer_FailsTheAttempt()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop(); // der Port ist jetzt geschlossen
        var sender = SenderTo(port);

        await Assert.That(() => sender.SendAsync("a@example.test", "Betreff", "Text", CancellationToken.None))
            .Throws<SocketException>();
    }
}
