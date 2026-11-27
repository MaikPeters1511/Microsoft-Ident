using MailKit.Security;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;

namespace App.Infrastructure.Mail;

public static class SmtpSettings
{
    /// <summary>
    /// Außerhalb der Entwicklung immer verschlüsselt und ohne Ausweichen: "StartTls" (Standard) verlangt STARTTLS,
    /// "Tls" verschlüsselt von Beginn an. Unverschlüsselt geht es nur lokal gegen Mailpit.
    /// </summary>
    public static SecureSocketOptions Security(IConfiguration configuration, IHostEnvironment environment) =>
        configuration["Smtp:Security"] switch
        {
            null or "" => environment.IsDevelopment() ? SecureSocketOptions.None : SecureSocketOptions.StartTls,
            "StartTls" => SecureSocketOptions.StartTls,
            "Tls" => SecureSocketOptions.SslOnConnect,
            _ => throw new InvalidOperationException("Smtp:Security muss StartTls oder Tls sein."),
        };

    /// <summary>null, wenn der Mailserver keine Anmeldung braucht.</summary>
    public static (string User, string Password)? Credentials(IConfiguration configuration) =>
        configuration["Smtp:User"] is { Length: > 0 } user && configuration["Smtp:Password"] is { Length: > 0 } password
            ? (user, password)
            : null;
}
