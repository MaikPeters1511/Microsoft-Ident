using App.Application.Abstractions;
using MailKit;
using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using MimeKit;

namespace App.Infrastructure.Mail;

public sealed class SmtpMailSender(IConfiguration configuration, IHostEnvironment environment,
    ILogger<SmtpMailSender> logger) : IMailSender
{
    public async Task SendAsync(string to, string subject, string body, CancellationToken ct)
    {
        var endpoint = new Uri(configuration["Smtp:Endpoint"]
            ?? throw new InvalidOperationException("Smtp:Endpoint ist nicht konfiguriert."));

        using var message = new MimeMessage();
        message.From.Add(MailboxAddress.Parse(configuration["Smtp:From"] ?? "no-reply@app.test"));
        message.To.Add(MailboxAddress.Parse(to));
        message.Subject = subject;
        message.Body = new TextPart("plain") { Text = body };

        using var client = new SmtpClient();
        var security = SmtpSettings.Security(configuration, environment);
        // Eigene Frist je Versuch: Ein schweigender Server endete sonst erst als Abbruch, ohne Wiederholung.
        var patience = configuration.GetValue("Smtp:Timeout", TimeSpan.FromSeconds(10));
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(patience);
        var sent = false;
        try
        {
            await client.ConnectAsync(endpoint.Host, endpoint.Port, security, deadline.Token);
            if (SmtpSettings.Credentials(configuration) is var (user, password))
                await client.AuthenticateAsync(user, password, deadline.Token);
            await client.SendAsync(new SendRequest(message), deadline.Token);
            sent = true;
            await client.DisconnectAsync(true, deadline.Token);
        }
        catch (OperationCanceledException e) when (!sent && !ct.IsCancellationRequested)
        {
            throw new TimeoutException("Der Mailserver antwortet nicht.", e);
        }
        catch (SmtpCommandException e) when (!sent && MailFailures.IsRejection(e))
        {
            throw new MailRejectedException((int)e.StatusCode, e);
        }
        // Nach dem Senden nie scheitern: Eine Wiederholung stellte die Nachricht doppelt zu.
        catch (Exception e) when (sent)
        {
            logger.LogWarning(e, "Die Verbindung zum Mailserver wurde nicht sauber beendet.");
        }
    }
}
