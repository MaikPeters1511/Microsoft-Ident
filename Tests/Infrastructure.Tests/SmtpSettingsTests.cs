using App.Infrastructure.Mail;
using MailKit.Security;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Hosting.Internal;

namespace App.Infrastructure.Tests;

public class SmtpSettingsTests
{
    private static IConfiguration Settings(params (string Key, string Value)[] values) => new ConfigurationBuilder()
        .AddInMemoryCollection(values.ToDictionary(v => v.Key, v => (string?)v.Value)).Build();

    private static IHostEnvironment In(string environment) => new HostingEnvironment { EnvironmentName = environment };

    [Test]
    public async Task Development_WithoutSetting_SendsToTheLocalTrap_Unencrypted() =>
        await Assert.That(SmtpSettings.Security(Settings(), In(Environments.Development)))
            .IsEqualTo(SecureSocketOptions.None);

    // StartTls verlangt die Verschlüsselung: Bietet der Server sie nicht an, wird nichts gesendet.
    [Test]
    [Arguments(null, SecureSocketOptions.StartTls)]
    [Arguments("", SecureSocketOptions.StartTls)]
    [Arguments("StartTls", SecureSocketOptions.StartTls)]
    [Arguments("Tls", SecureSocketOptions.SslOnConnect)]
    public async Task OutsideDevelopment_TheConnectionIsAlwaysEncrypted(string? configured, SecureSocketOptions expected)
    {
        var settings = configured is null ? Settings() : Settings(("Smtp:Security", configured));

        await Assert.That(SmtpSettings.Security(settings, In(Environments.Production))).IsEqualTo(expected);
    }

    [Test]
    [Arguments("None")]
    [Arguments("Auto")]
    [Arguments("StartTlsWhenAvailable")]
    [Arguments("starttls")]
    public void OtherValues_AreRejected(string configured) =>
        Assert.Throws<InvalidOperationException>(() =>
            SmtpSettings.Security(Settings(("Smtp:Security", configured)), In(Environments.Production)));

    [Test]
    public async Task Credentials_AreOptional_AndUsedAsAPair()
    {
        await Assert.That(SmtpSettings.Credentials(Settings())).IsNull();
        await Assert.That(SmtpSettings.Credentials(Settings(("Smtp:User", ""), ("Smtp:Password", "")))).IsNull();

        var credentials = SmtpSettings.Credentials(Settings(("Smtp:User", "app"), ("Smtp:Password", "geheim")));

        await Assert.That(credentials).IsEqualTo(("app", "geheim"));
    }

    [Test]
    // Eine falsche Einstellung lässt sich beheben; die Nachricht darf deshalb nicht verloren gehen.
    public async Task WrongCredentials_AreNotFinal() =>
        await Assert.That(MailFailures.IsRejection(new AuthenticationException("abgelehnt"))).IsFalse();
}
