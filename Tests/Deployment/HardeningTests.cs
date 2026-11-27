using System.Net;
using System.Text.RegularExpressions;
using App.Specs.Support;

namespace App.Deployment.Tests;

[NotInParallel]
public class HardeningTests
{
    private const string KeyFiles = "cat /var/lib/app/keys/*.xml";

    [Test]
    public async Task StoredKeys_AreEncrypted()
    {
        var stack = await Stack.GetAsync();

        var keys = await stack.RequireAsync("exec", "-T", "api", "sh", "-c", KeyFiles);

        await Assert.That(keys).Contains("EncryptedData");
        await Assert.That(keys).DoesNotContain("<masterKey").And.DoesNotContain("unencrypted form");
    }

    [Test]
    public async Task ChangedCertificate_KeepsTwoFactorUsable()
    {
        var stack = await Stack.GetAsync();
        var address = Visitor.NewAddress();
        string key;
        long used;
        using (var visitor = new Visitor(stack))
        {
            await visitor.CreateAccountAsync(address);
            (await visitor.SignInAsync(address)).EnsureSuccessStatusCode();
            var setup = await Visitor.JsonAsync(await visitor.PostAsync("/api/auth/two-factor/setup", new { }));
            key = setup.GetProperty("sharedKey").GetString()!;
            used = Totp.Window();
            (await visitor.PostAsync("/api/auth/two-factor/enable", new { code = Totp.CodeAt(key, used) }))
                .EnsureSuccessStatusCode();
        }

        // Dauerhaft gewechselt: Die folgenden Tests laufen mit dem neuen und dem früheren Zertifikat.
        stack.ChangeKeyCertificate(Stack.NewKeyCertificate());
        await stack.UpAsync("--force-recreate");

        using var later = new Visitor(stack);
        var first = await Visitor.JsonAsync(await later.SignInAsync(address));
        await Assert.That(first.GetProperty("twoFactorRequired").GetBoolean()).IsTrue();
        var next = Math.Max(used + 1, Totp.Window());
        var second = await later.PostAsync("/api/auth/login/two-factor", new { code = Totp.CodeAt(key, next) });
        await Assert.That(second.StatusCode).IsEqualTo(HttpStatusCode.NoContent);
    }

    [Test]
    public async Task Containers_RunRestricted()
    {
        var stack = await Stack.GetAsync();
        foreach (var service in new[] { "db", "api", "migrate", "web" })
        {
            var state = (await Docker.RunAsync(["inspect", "-f",
                "{{.HostConfig.ReadonlyRootfs}}|{{json .HostConfig.CapDrop}}|{{json .HostConfig.CapAdd}}|"
                + "{{json .HostConfig.SecurityOpt}}|{{.HostConfig.Privileged}}|{{.HostConfig.Memory}}|{{.HostConfig.PidsLimit}}",
                await stack.ContainerAsync(service)])).Output.Trim().Split('|');
            await Assert.That(state[0]).IsEqualTo("true");
            await Assert.That(state[1]).IsEqualTo("[\"ALL\"]");
            await Assert.That(state[2]).IsEqualTo("null");
            await Assert.That(state[3]).Contains("no-new-privileges:true");
            await Assert.That(state[4]).IsEqualTo("false");
            await Assert.That(long.Parse(state[5])).IsGreaterThan(0);
            await Assert.That(long.Parse(state[6])).IsGreaterThan(0);
        }
        foreach (var (service, target) in new[] { ("db", "/usr/lib/test"), ("api", "/app/Api.dll"), ("web", "/usr/share/nginx/html/index.html") })
        {
            // Kein Prozess läuft als Root; geprüft am laufenden Dienst, nicht an der Einstellung.
            var lines = await stack.RequireAsync("exec", "-T", service, "sh", "-c",
                "grep -h '^Uid:' /proc/[0-9]*/status 2>/dev/null; true");
            var users = lines.Split('\n', StringSplitOptions.RemoveEmptyEntries)
                .Select(line => line.Split('\t', StringSplitOptions.RemoveEmptyEntries)[1].Trim()).ToList();
            await Assert.That(users).IsNotEmpty();
            await Assert.That(users).DoesNotContain("0");
            var write = await stack.ComposeAsync(["exec", "-T", service, "sh", "-c", $"touch {target}"]);
            await Assert.That(write.Code).IsNotEqualTo(0);
        }
    }

    [Test]
    public async Task MissingCertificate_StopsTheApi_WithoutNewKeys()
    {
        var stack = await Stack.GetAsync();
        // "run" mischt eigene Statusmeldungen in die Ausgabe; deshalb die Markierung.
        async Task<int> CountAsync() => int.Parse(Regex.Match(await stack.RequireAsync("run", "--rm", "--no-deps", "-T",
            "--entrypoint", "sh", "api", "-c", "echo keys=$(ls /var/lib/app/keys | wc -l)"), @"keys=\s*(\d+)").Groups[1].Value);
        var before = await CountAsync();
        await Assert.That(before).IsGreaterThan(0);
        var restore = stack.SnapshotKeyCertificates();
        try
        {
            var other = Stack.NewKeyCertificate();
            stack.Write("secrets/DataProtection__Certificate", other.Certificate);
            stack.Write("secrets/DataProtection__CertificateKey", other.Key);
            stack.Write("secrets/DataProtection__PreviousCertificates", "");

            var result = await stack.ComposeAsync(["up", "-d", "--wait", "--force-recreate", "--no-deps", "api"]);

            await Assert.That(result.Code).IsNotEqualTo(0);
            var logs = (await stack.ComposeAsync(["logs", "--no-color", "api"])).Output;
            await Assert.That(logs).Contains("DataProtection:Certificate passt nicht");
            await Assert.That(logs).DoesNotContain("PRIVATE KEY");
            await Assert.That(await CountAsync()).IsEqualTo(before);
        }
        finally
        {
            restore();
            await stack.RecreateApiAsync();
        }
    }
}
