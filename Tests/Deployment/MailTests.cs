namespace App.Deployment.Tests;

[NotInParallel]
public class MailTests
{
    private static async Task<string> ApiLogsAsync(Stack stack) =>
        (await stack.ComposeAsync(["logs", "--no-color", "api"])).Output;

    private static async Task<string> WaitForLogAsync(Stack stack, string expected)
    {
        var logs = "";
        for (var i = 0; i < 40 && !logs.Contains(expected, StringComparison.Ordinal); i++)
        {
            await Task.Delay(1000);
            logs = await ApiLogsAsync(stack);
        }
        return logs;
    }

    [Test]
    public async Task Mail_IsDelivered_WithEncryptionAndSignIn()
    {
        var stack = await Stack.GetAsync();
        using var visitor = new Visitor(stack);
        var address = Visitor.NewAddress();

        await visitor.RegisterAsync(address);

        var delivered = await stack.Mail.ReceivesAsync(address, TimeSpan.FromSeconds(30));
        await Assert.That(delivered ? "zugestellt" : await ApiLogsAsync(stack)).IsEqualTo("zugestellt");
    }

    [Test]
    public async Task ServerWithoutEncryption_GetsNothing()
    {
        var stack = await Stack.GetAsync();
        var address = Visitor.NewAddress();
        try
        {
            await stack.RecreateApiAsync(new Dictionary<string, string> { ["SMTP_ENDPOINT"] = "tcp://plainmail:1025" });
            using var visitor = new Visitor(stack);

            await visitor.RegisterAsync(address);
            var logs = await WaitForLogAsync(stack, "STARTTLS");

            await Assert.That(logs).Contains("STARTTLS");
            await Assert.That(await stack.PlainMail.ReceivesAsync(address, TimeSpan.FromSeconds(3))).IsFalse();
            await Assert.That(logs).DoesNotContain(stack.MailPassword);
        }
        finally { await stack.RecreateApiAsync(); }
    }

    [Test]
    public async Task RevokedCertificate_GetsNothing()
    {
        var stack = await Stack.GetAsync();
        var address = Visitor.NewAddress();
        try
        {
            await stack.RecreateApiAsync(new Dictionary<string, string> { ["SMTP_ENDPOINT"] = "tcp://revokedmail:1025" });
            using var visitor = new Visitor(stack);

            await visitor.RegisterAsync(address);
            var logs = await WaitForLogAsync(stack, "certificate revoked");

            await Assert.That(logs).Contains("certificate revoked");
            await Assert.That(await stack.RevokedMail.ReceivesAsync(address, TimeSpan.FromSeconds(3))).IsFalse();
            await Assert.That(logs).DoesNotContain(stack.MailPassword);
        }
        finally { await stack.RecreateApiAsync(); }
    }

    [Test]
    public async Task MissingRevocationList_GetsNothing()
    {
        var stack = await Stack.GetAsync();
        var address = Visitor.NewAddress();
        try
        {
            // Die neu erstellte API hat noch keine Sperrliste zwischengespeichert.
            await stack.RequireAsync("stop", "crl");
            await stack.RecreateApiAsync();
            using var visitor = new Visitor(stack);

            await visitor.RegisterAsync(address);
            var logs = await WaitForLogAsync(stack, "unable to get certificate CRL");

            await Assert.That(logs).Contains("unable to get certificate CRL");
            await Assert.That(await stack.Mail.ReceivesAsync(address, TimeSpan.FromSeconds(3))).IsFalse();
        }
        finally
        {
            await stack.RequireAsync("start", "crl");
            await stack.RecreateApiAsync();
        }
    }

    [Test]
    public async Task WrongCredentials_AreLoggedWithoutPassword()
    {
        var stack = await Stack.GetAsync();
        var address = Visitor.NewAddress();
        const string wrong = "falsches-mail-passwort";
        try
        {
            stack.Write("secrets/Smtp__Password", wrong);
            await stack.RecreateApiAsync();
            using var visitor = new Visitor(stack);

            await visitor.RegisterAsync(address);
            // Der Name mit Namensraum: Auch ein Zertifikatsfehler enthält eine "AuthenticationException".
            var logs = await WaitForLogAsync(stack, "MailKit.Security.AuthenticationException");

            await Assert.That(logs).Contains("MailKit.Security.AuthenticationException");
            await Assert.That(await stack.Mail.ReceivesAsync(address, TimeSpan.FromSeconds(3))).IsFalse();
            await Assert.That(logs).DoesNotContain(wrong);
            await Assert.That(logs).DoesNotContain(stack.MailPassword);
        }
        finally
        {
            stack.Write("secrets/Smtp__Password", stack.MailPassword);
            await stack.RecreateApiAsync();
        }
    }
}
