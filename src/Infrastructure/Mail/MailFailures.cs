using System.Net.Sockets;
using MailKit;
using MailKit.Net.Smtp;
using MailKit.Security;

namespace App.Infrastructure.Mail;

public static class MailFailures
{
    /// <summary>Kann ein späterer Versuch gelingen? Bei SMTP sind 4xx vorübergehend, 5xx endgültig.</summary>
    public static bool IsTransient(Exception e) => e switch
    {
        SmtpCommandException command => (int)command.StatusCode is >= 400 and < 500,
        SocketException or IOException or TimeoutException or SslHandshakeException or ProtocolException => true,
        _ => false,
    };
}
