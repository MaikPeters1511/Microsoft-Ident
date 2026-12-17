using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace App.Deployment.Tests;

[NotInParallel]
public class DeliveryTests
{
    private const string Open = "SELECT count(*) FROM wolverine_incoming_envelopes WHERE status <> 'Handled'";
    private const string Dead = "SELECT count(*) FROM wolverine_dead_letters";
    private static readonly TimeSpan Patience = TimeSpan.FromMinutes(3);

    private static async Task<Stack> CleanAsync()
    {
        var stack = await Stack.GetAsync();
        await stack.StartMailAsync();
        await stack.RecreateApiAsync(); // frisches Kontingent und frisches Log
        await Assert.That((await stack.DeliveryAsync("delivery-discard")).Code).IsEqualTo(0);
        return stack;
    }

    private static async Task<int> CountAsync(Stack stack, string sql) =>
        int.Parse(await DatabaseTests.AdminSqlAsync(stack, sql));

    private static async Task EventuallyAsync(Func<Task<bool>> condition, string what)
    {
        var deadline = DateTime.UtcNow + Patience;
        while (!await condition())
        {
            if (DateTime.UtcNow > deadline) throw new TimeoutException($"Nicht eingetreten: {what}");
            await Task.Delay(2000);
        }
    }

    /// <summary>Alles, was zur Zustellung gespeichert ist, einschließlich der binär gespeicherten Inhalte.</summary>
    private static async Task<string> StoredAsync(Stack stack)
    {
        var dump = await stack.RequireAsync("exec", "-T", "db", "pg_dump", "-U", "postgres", "-d", "appdb",
            "--data-only", "--column-inserts", "--table=public.wolverine_*", "--table=public.\"FailedRegistrations\"");
        var decoded = Regex.Matches(dump, @"'\\x(?<hex>[0-9a-f]+)'")
            .Select(m => Encoding.Latin1.GetString(Convert.FromHexString(m.Groups["hex"].Value)));
        return dump + string.Join('\n', decoded);
    }

    private static async Task<string> RejectOneAsync(Stack stack)
    {
        using var visitor = new Visitor(stack);
        var address = $"deploy-{Guid.NewGuid():N}@abgelehnt.test";
        await visitor.RegisterAsync(address);
        await EventuallyAsync(async () => await CountAsync(stack, Dead) == 1, "gescheiterte Nachricht");
        return address;
    }

    [Test]
    public async Task Restart_DeliversOpenMail()
    {
        var stack = await CleanAsync();
        await stack.StopMailAsync();
        var address = Visitor.NewAddress();
        using (var visitor = new Visitor(stack)) await visitor.RegisterAsync(address);
        await EventuallyAsync(async () => await CountAsync(stack, Open + " AND attempts >= 1") == 1, "wartende Nachricht");

        await stack.RecreateApiAsync();
        await stack.StartMailAsync();

        await Assert.That(await stack.Mail.ReceivesAsync(address, Patience)).IsTrue();
    }

    [Test]
    public async Task TransientRejection_IsDeliveredLater()
    {
        var stack = await CleanAsync();
        await stack.RecreateApiAsync(new Dictionary<string, string> { ["SMTP_USER"] = "falsch" });
        var address = Visitor.NewAddress();
        using (var visitor = new Visitor(stack)) await visitor.RegisterAsync(address);
        await EventuallyAsync(async () => await CountAsync(stack, Open + " AND attempts >= 1") == 1, "wartende Nachricht");
        await Assert.That(await CountAsync(stack, Dead)).IsEqualTo(0);

        await stack.RecreateApiAsync();

        await Assert.That(await stack.Mail.ReceivesAsync(address, Patience)).IsTrue();
    }

    [Test]
    public async Task RejectedRecipient_FailsAtOnce_AndTheCheckReportsIt()
    {
        var stack = await CleanAsync();

        var address = await RejectOneAsync(stack);
        var check = await stack.DeliveryAsync("delivery-check");

        await Assert.That(await CountAsync(stack, Open)).IsEqualTo(0);
        await Assert.That(check.Code).IsEqualTo(1);
        await Assert.That(check.Output).Contains("Gescheiterte Nachrichten, Confirmation: 1");
        await Assert.That(check.Output).DoesNotContain(address).And.DoesNotContain("@");
    }

    [Test]
    public async Task Retry_AfterTheFix_Delivers()
    {
        var stack = await CleanAsync();
        var address = await RejectOneAsync(stack);
        await stack.StartMailAsync(new Dictionary<string, string> { ["MAIL_ALLOWED"] = ".*" });
        try
        {
            var retry = await stack.DeliveryAsync("delivery-retry");

            await Assert.That(retry.Code).IsEqualTo(0);
            await Assert.That(retry.Output).Contains("Erneut eingestellt: 1");
            await Assert.That(await stack.Mail.ReceivesAsync(address, Patience)).IsTrue();
            await EventuallyAsync(async () => (await stack.DeliveryAsync("delivery-check")).Code == 0, "nichts zu melden");
        }
        finally { await stack.StartMailAsync(); }
    }

    [Test]
    public async Task Discard_RemovesFailures()
    {
        var stack = await CleanAsync();
        await RejectOneAsync(stack);

        var discard = await stack.DeliveryAsync("delivery-discard");

        await Assert.That(discard.Code).IsEqualTo(0);
        await Assert.That(await CountAsync(stack, Dead)).IsEqualTo(0);
        await Assert.That((await stack.DeliveryAsync("delivery-check")).Code).IsEqualTo(0);
    }

    [Test]
    public async Task ExpiredFailures_AreDeleted()
    {
        var stack = await CleanAsync();
        await RejectOneAsync(stack);
        await Assert.That(await CountAsync(stack, Dead
            + " WHERE expires BETWEEN now() + interval '6 days' AND now() + interval '7 days 1 minute'")).IsEqualTo(1);

        await DatabaseTests.AdminSqlAsync(stack, "UPDATE wolverine_dead_letters SET expires = now() - interval '1 minute'");

        await EventuallyAsync(async () => await CountAsync(stack, Dead) == 0, "gelöscht");
    }

    [Test]
    public async Task DeliveredMail_IsRemovedWithinAnHour()
    {
        var stack = await CleanAsync();
        var address = Visitor.NewAddress();
        using (var visitor = new Visitor(stack)) await visitor.RegisterAsync(address);
        await Assert.That(await stack.Mail.ReceivesAsync(address, Patience)).IsTrue();
        const string handled = "SELECT count(*) FROM wolverine_incoming_envelopes WHERE status = 'Handled'";
        await EventuallyAsync(async () => await CountAsync(stack, handled) >= 1, "zugestellt vermerkt");
        await Assert.That(await CountAsync(stack, handled + " AND keep_until > now() + interval '55 minutes'")).IsEqualTo(0);

        await DatabaseTests.AdminSqlAsync(stack, "UPDATE wolverine_incoming_envelopes SET keep_until = now() WHERE status = 'Handled'");

        await EventuallyAsync(async () => await CountAsync(stack, handled) == 0, "gelöscht");
    }

    [Test]
    public async Task StoredMails_ContainNoSecrets_AndTheDelayedLinkWorks()
    {
        var stack = await CleanAsync();
        var existing = Visitor.NewAddress();
        var pending = Visitor.NewAddress();
        using var visitor = new Visitor(stack);
        await visitor.CreateAccountAsync(existing);
        await stack.StopMailAsync();
        (await visitor.PostAsync("/api/auth/forgot-password", new { email = existing })).EnsureSuccessStatusCode();
        await visitor.RegisterAsync(pending);
        await EventuallyAsync(async () => await CountAsync(stack, Open + " AND attempts >= 1") == 2, "zwei wartende");

        var stored = await StoredAsync(stack);

        // Gegenprobe der Suche: Die Adressen sind zu finden.
        await Assert.That(stored).Contains(existing).And.Contains(pending);
        foreach (var secret in new[] { "token", "reset-password", "confirm-email", "https://", Visitor.Password })
            await Assert.That(stored.Contains(secret, StringComparison.OrdinalIgnoreCase)).IsFalse();

        await stack.StartMailAsync();
        var (accountId, token) = await stack.Mail.LinkAsync(existing, "/reset-password", Patience);
        var reset = await visitor.PostAsync("/api/auth/reset-password", new { accountId, token, password = Visitor.Password });
        await Assert.That(reset.StatusCode).IsEqualTo(HttpStatusCode.NoContent);
    }

    [Test]
    public async Task ObsoleteConfirmation_IsNotSent()
    {
        var stack = await CleanAsync();
        await stack.StopMailAsync();
        var address = Visitor.NewAddress();
        using (var visitor = new Visitor(stack)) await visitor.RegisterAsync(address);
        await EventuallyAsync(async () => await CountAsync(stack, Open + " AND attempts >= 1") == 1, "wartende Nachricht");

        await DatabaseTests.AdminSqlAsync(stack,
            $"UPDATE \"AspNetUsers\" SET \"EmailConfirmed\" = true WHERE \"Email\" = '{address}'");
        await stack.StartMailAsync();

        await EventuallyAsync(async () => await CountAsync(stack, Open) == 0, "erledigt");
        await Assert.That(await CountAsync(stack, Dead)).IsEqualTo(0);
        await Assert.That(await stack.Mail.ReceivesAsync(address, TimeSpan.FromSeconds(5))).IsFalse();
    }

    [Test]
    public async Task FailedRegistration_IsReported_WithoutAddressOrPassword()
    {
        var stack = await CleanAsync();
        var address = Visitor.NewAddress();
        await DatabaseTests.AdminSqlAsync(stack, "REVOKE INSERT ON \"AspNetUsers\" FROM app_api");
        try
        {
            using var visitor = new Visitor(stack);
            await visitor.RegisterAsync(address);

            await EventuallyAsync(async () => await CountAsync(stack, "SELECT count(*) FROM \"FailedRegistrations\"") == 1,
                "festgehalten");
            var check = await stack.DeliveryAsync("delivery-check");
            var stored = await StoredAsync(stack);
            var logs = (await stack.ComposeAsync(["logs", "--no-color", "api"])).Output;

            await Assert.That(check.Code).IsEqualTo(1);
            await Assert.That(check.Output).Contains("Gescheiterte Registrierungen");
            foreach (var text in new[] { check.Output, stored })
                await Assert.That(text).DoesNotContain(address).And.DoesNotContain(Visitor.Password);
            await Assert.That(logs).DoesNotContain(Visitor.Password);
        }
        finally
        {
            await DatabaseTests.AdminSqlAsync(stack, "GRANT INSERT ON \"AspNetUsers\" TO app_api");
            await stack.DeliveryAsync("delivery-discard");
        }
    }

    [Test]
    public async Task NothingToReport_ExitsZero()
    {
        var stack = await CleanAsync();

        var check = await stack.DeliveryAsync("delivery-check");

        await Assert.That(check.Code).IsEqualTo(0);
        await Assert.That(check.Output).Contains("Zustellung in Ordnung");
    }

    // Die Änderung ist schon wirksam. Scheiterte die Anfrage, hielte die Person sie für misslungen.
    [Test]
    public async Task FailedStorage_DoesNotFailTheCompletedChange()
    {
        var stack = await CleanAsync();
        var address = Visitor.NewAddress();
        using var visitor = new Visitor(stack);
        await visitor.CreateAccountAsync(address);
        (await visitor.PostAsync("/api/auth/forgot-password", new { email = address })).EnsureSuccessStatusCode();
        var (accountId, token) = await stack.Mail.LinkAsync(address, "/reset-password");
        await DatabaseTests.AdminSqlAsync(stack, "REVOKE INSERT ON wolverine_incoming_envelopes FROM app_api");
        try
        {
            var reset = await visitor.PostAsync("/api/auth/reset-password", new { accountId, token, password = Visitor.Password });
            var logs = (await stack.ComposeAsync(["logs", "--no-color", "api"])).Output;

            await Assert.That(reset.StatusCode).IsEqualTo(HttpStatusCode.NoContent);
            // Die Nachricht fehlt dann; davon steht nur ihre Art und Kennung im Log (seit Wolverine 7 ohne den Namespace).
            await Assert.That(logs).Contains("AccountMail#").And.Contains("it has been discarded");
            await Assert.That(logs).DoesNotContain(address).And.DoesNotContain(token).And.DoesNotContain(Visitor.Password);
        }
        finally { await DatabaseTests.AdminSqlAsync(stack, "GRANT INSERT ON wolverine_incoming_envelopes TO app_api"); }
    }

    [Test]
    public async Task DeliveryWorks_WithRestrictedRights()
    {
        var stack = await CleanAsync();
        var address = Visitor.NewAddress();
        using (var visitor = new Visitor(stack)) await visitor.CreateAccountAsync(address);
        var (user, password) = await DatabaseTests.ApiAccountAsync(stack);

        foreach (var sql in new[] { "DROP TABLE wolverine_incoming_envelopes",
            "ALTER TABLE wolverine_dead_letters ADD COLUMN boese int", "TRUNCATE wolverine_dead_letters" })
        {
            var result = await DatabaseTests.SqlAsync(stack, user, password, sql);
            await Assert.That(result.Code).IsNotEqualTo(0);
            await Assert.That(result.Output.Contains("permission denied") || result.Output.Contains("must be owner")).IsTrue();
        }
        var logs = (await stack.ComposeAsync(["logs", "--no-color", "api"])).Output;
        await Assert.That(logs).DoesNotContain("permission denied");
    }
}
