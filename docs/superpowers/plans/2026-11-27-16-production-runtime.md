# Lauffähig im Zielbetrieb (Produktionsreife, Etappe 1) – Implementierungsplan (Stufe 16)

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Die Anwendung läuft mit einer Docker-Compose-Zusammenstellung wie im Betrieb: HTTPS-Eingang, API, PostgreSQL, eigener Schema-Schritt, geprüfte Einstellungen, eigener Mailserver.

**Architecture:** `web` (nginx ohne Root) liefert den Angular-Build und leitet `/api` an `api` weiter. `api` vertraut Weiterleitungsangaben nur von der festen Adresse des Eingangs. Dasselbe API-Image kennt die Befehle `migrate` und `healthcheck`. Die Datenbank liegt in einem internen Netz. Betriebstests in `Tests/Deployment` starten die Zusammenstellung mit einer Wegwerf-CA und Mailpit mit TLS und Anmeldung.

**Tech Stack:** .NET 11, Angular 22, Docker Compose (lokal 5.7.1), nginx. **Keine neuen NuGet- oder npm-Pakete** (`KeyPerFile` gehört zum ASP.NET-Framework; Datenbankprüfung und Test-Zertifikate ohne Zusatzpaket). Keine EF-Migration.

**Spec:** `UserStories/archive/2026-11-27-production-runtime.openspec.md` (Annahmen mit der Zustimmung zum Plan bestätigt).

## Downloads (mit der Freigabe der Ausführung genehmigt)
| Image (Digest beim Planen) | Quelle | Größe komprimiert (arm64) |
|---|---|---|
| `mcr.microsoft.com/dotnet/sdk:11.0@sha256:2794448a07118a6eaf00f29ab5d2bf44928517ce5ff86505a63a69230374f599` | Microsoft Artifact Registry | 337 MB |
| `mcr.microsoft.com/dotnet/aspnet:11.0@sha256:ca396ece3f2a2e62c7a03f1d7d710b8bc7e8c9dea5597d091178d9f5bfca13f0` | Microsoft Artifact Registry | 108 MB |
| `node:24-alpine@sha256:116b800c3754b440ee0aa3ed2f20f5bf3d99a554bfd9adeea09ea8017f6e85f5` | Docker Hub (offizielles Image) | 62 MB |
| `nginxinc/nginx-unprivileged:stable-alpine@sha256:f5116ed4606f3eb015dd4a8e28cb9b351476dc0ad4bc6e9f93b19cec130cdf03` | Docker Hub (Herausgeber nginx) | 26 MB |

Zusammen rund 533 MB. `postgres:18.6` und `axllent/mailpit:v1.34.0` sind schon vorhanden. Beim Bauen lädt der Container die **bereits verwendeten** Pakete erneut: NuGet von nuget.org (Versionen aus `Directory.Packages.props`), npm von der npm-Registry (`npm ci` nach `package-lock.json`). Andere Downloads sind nicht erlaubt; wäre einer nötig, **anhalten und fragen**. Die Images werden mit Digest eingetragen.

## Global Constraints
- Branch `feature/account-authentication`; **nicht pushen, nicht mergen, nichts deployen.** Conventional Commits mit `Co-Authored-By: Claude Sonnet 5.5 <noreply@anthropic.com>`. Commit nur nach grünem Lauf (`&&`).
- Test vor Implementierung, jeden neuen Test zuerst rot sehen. Alle Tests in `Tests/`.
- **Keine Geheimnisse** in Repository, Images, Logs oder Ausgaben. Testschlüssel und -passwörter entstehen zur Laufzeit in einem temporären Ordner und werden danach gelöscht.
- Die Zertifikatsprüfung wird **nirgends abgeschaltet**, weder im Code noch in Tests (Tests vertrauen gezielt ihrer Test-CA).
- Das Volume `app-postgres-data` enthält ein echtes lokales Konto: **nicht anfassen**. Die Betriebstests verwenden nur das Compose-Projekt `app-prod-test` und räumen nur dessen Volumes ab. Kein `docker system prune`, kein `docker volume prune`.
- Die Entwicklung mit Aspire bleibt unverändert. Vor Testläufen `aspire stop --non-interactive`.
- `Tests/Deployment` steht **nicht** in `App.slnx` (braucht Images und Minuten); `scripts/verify.sh` führt es immer mit aus.
- `SpecCoverageTests` ist seit der neuen Spec rot und wird erst in Task 6 grün; bis dahin kein Commit.

---

### Task 1: Einstellungen beim Start prüfen

**Files:** Modify: `src/Api/Security/ProductionSettings.cs`, `src/Api/Program.cs`, `Tests/Api.Tests/ProductionSettingsTests.cs`

**Interfaces – Produces:** `ProductionSettings.Ensure(IConfiguration)` wirft `InvalidOperationException`, deren Meldung **alle** betroffenen Einstellungsnamen nennt, nie Werte. Neue Einstellungen: `Proxy:Address`, `Smtp:Security` (leer, `StartTls`, `Tls`), `Smtp:User`, `Smtp:Password`.

- [ ] **Step 1: Rote Tests.** `ProductionSettingsTests` so umbauen, dass eine vollständige Grundmenge je Test geändert wird:
```csharp
    private static Dictionary<string, string?> Complete() => new()
    {
        ["App:PublicUrl"] = "https://app.intern.example", ["Passkeys:ServerDomain"] = "app.intern.example",
        ["AllowedHosts"] = "app.intern.example", ["ConnectionStrings:appdb"] = "Host=db;Password=sehr-geheim",
        ["Smtp:Endpoint"] = "tcp://mail.intern.example:587", ["Smtp:From"] = "app@intern.example",
        ["DataProtection:KeysPath"] = "/schluessel", ["Proxy:Address"] = "172.30.0.10",
    };

    private static InvalidOperationException Failure(string key, string? value)
    {
        var settings = Complete();
        settings[key] = value;
        return Assert.Throws<InvalidOperationException>(() => ProductionSettings.Ensure(
            new ConfigurationBuilder().AddInMemoryCollection(settings).Build()));
    }

    [Test]
    [Arguments("App:PublicUrl", null)]
    [Arguments("App:PublicUrl", "http://app.intern.example")]
    [Arguments("App:PublicUrl", "kein-url")]
    [Arguments("Passkeys:ServerDomain", null)]
    [Arguments("AllowedHosts", null)]
    [Arguments("AllowedHosts", "*")]
    [Arguments("AllowedHosts", "app.intern.example;*")]
    [Arguments("AllowedHosts", "anderer.intern.example")]
    [Arguments("ConnectionStrings:appdb", " ")]
    [Arguments("Smtp:Endpoint", null)]
    [Arguments("Smtp:Endpoint", "mail ohne schema")]
    [Arguments("Smtp:From", null)]
    [Arguments("Smtp:From", "keine-adresse")]
    [Arguments("Smtp:Security", "None")]
    [Arguments("DataProtection:KeysPath", " ")]
    [Arguments("Proxy:Address", null)]
    [Arguments("Proxy:Address", "eingang")]
    public async Task MissingSettings_StopTheStart(string key, string? value)
    {
        var message = Failure(key, value).Message;

        await Assert.That(message).Contains(key);
        await Assert.That(message).DoesNotContain("sehr-geheim");
    }

    [Test]
    [Arguments("https://192.168.1.20")]
    [Arguments("https://[fd00::1]")]
    public async Task IpAddress_StopsTheStart(string url) =>
        await Assert.That(Failure("App:PublicUrl", url).Message).Contains("IP-Adresse");

    [Test]
    [Arguments("andere.example")]
    [Arguments("example")]
    [Arguments("www.app.intern.example")]
    [Arguments("pp.intern.example")]
    public async Task ForeignPasskeyDomain_StopsTheStart(string domain) =>
        await Assert.That(Failure("Passkeys:ServerDomain", domain).Message).Contains("Passkeys:ServerDomain");

    [Test]
    [Arguments("Smtp:User", "app")]
    [Arguments("Smtp:Password", "sehr-geheim")]
    public async Task IncompleteMailCredentials_StopTheStart(string key, string value)
    {
        var message = Failure(key, value).Message;

        await Assert.That(message).Contains("Smtp:User").And.Contains("Smtp:Password");
        await Assert.That(message).DoesNotContain("sehr-geheim");
    }

    [Test]
    [Arguments("Passkeys:ServerDomain", "intern.example")]
    [Arguments("App:PublicUrl", "https://app.intern.example:8443")]
    [Arguments("Smtp:Security", "Tls")]
    [Arguments("Smtp:Security", "")]
    [Arguments("Smtp:User", "")]
    public void AllowedVariants_AreAccepted(string key, string value)
    {
        var settings = Complete();
        settings[key] = value;
        ProductionSettings.Ensure(new ConfigurationBuilder().AddInMemoryCollection(settings).Build());
    }
```
`OutsideDevelopment_TheApplicationChecksThem` setzt alle Werte aus `Complete()` per `UseSetting` und lässt `DataProtection:KeysPath` weg.
- [ ] **Step 2:** `dotnet test --project Tests/Api.Tests -- --treenode-filter "/*/*/ProductionSettingsTests/*"` → rot.
- [ ] **Step 3: Implementierung.**
```csharp
using System.Net;

namespace App.Api.Security;

/// <summary>Einstellungen, ohne die die Anwendung außerhalb der Entwicklung nicht starten darf.</summary>
public static class ProductionSettings
{
    public static void Ensure(IConfiguration configuration)
    {
        // Gesammelt, damit der Betrieb nicht für jeden Fehler neu starten muss. Nie Werte ausgeben.
        var problems = new List<string>();
        string? Required(string key)
        {
            var value = configuration[key];
            if (!string.IsNullOrWhiteSpace(value)) return value;
            problems.Add($"{key} fehlt.");
            return null;
        }

        var publicUrl = Required("App:PublicUrl");
        Uri? url = null;
        if (publicUrl is not null)
        {
            if (!Uri.TryCreate(publicUrl, UriKind.Absolute, out url) || url.Scheme != Uri.UriSchemeHttps)
                (url, _) = (null, Add("App:PublicUrl muss eine HTTPS-Adresse sein."));
            else if (url.HostNameType != UriHostNameType.Dns)
                (url, _) = (null, Add("App:PublicUrl darf keine IP-Adresse sein; Passkeys brauchen einen Namen."));
        }

        var domain = Required("Passkeys:ServerDomain");
        if (url is not null && domain is not null && !Covers(domain, url.Host))
            Add("Passkeys:ServerDomain muss der Hostname aus App:PublicUrl oder eine übergeordnete Domain sein.");

        var hosts = Required("AllowedHosts")?.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        // Mit "*" nähme die Anwendung jeden Host-Header an.
        if (hosts is not null && (hosts.Contains("*")
            || (url is not null && !hosts.Contains(url.Host, StringComparer.OrdinalIgnoreCase))))
            Add("AllowedHosts muss den Hostnamen aus App:PublicUrl nennen, ohne *.");

        Required("ConnectionStrings:appdb");
        // Ohne dauerhaften Speicher wären 2FA-Schlüssel und Sitzungen nach einem Neustart verloren.
        Required("DataProtection:KeysPath");

        if (Required("Smtp:Endpoint") is { } endpoint
            && !(Uri.TryCreate(endpoint, UriKind.Absolute, out var smtp) && smtp.Host.Length > 0 && smtp.Port > 0))
            Add("Smtp:Endpoint muss die Form tcp://host:port haben.");
        if (Required("Smtp:From") is { } from && !App.Domain.Accounts.EmailAddress.TryCreate(from, out _))
            Add("Smtp:From muss eine E-Mail-Adresse sein.");
        if (configuration["Smtp:Security"] is not (null or "" or "StartTls" or "Tls"))
            Add("Smtp:Security muss StartTls oder Tls sein.");
        if (string.IsNullOrEmpty(configuration["Smtp:User"]) != string.IsNullOrEmpty(configuration["Smtp:Password"]))
            Add("Smtp:User und Smtp:Password müssen gemeinsam angegeben werden.");

        if (Required("Proxy:Address") is { } proxy && !IPAddress.TryParse(proxy, out _))
            Add("Proxy:Address muss die IP-Adresse des Eingangs sein.");

        if (problems.Count > 0)
            throw new InvalidOperationException("Einstellungen unvollständig oder unzulässig: " + string.Join(" ", problems));

        bool Add(string problem) { problems.Add(problem); return false; }
    }

    // Eine übergeordnete Domain braucht mindestens zwei Teile; eine bloße Endung nimmt kein Browser an.
    private static bool Covers(string domain, string host) =>
        string.Equals(domain, host, StringComparison.OrdinalIgnoreCase)
        || (domain.Contains('.') && host.EndsWith("." + domain, StringComparison.OrdinalIgnoreCase));
}
```
In `Program.cs` direkt nach `CreateBuilder`: `builder.Configuration.AddKeyPerFile("/run/secrets", optional: true);` (Dateinamen wie `ConnectionStrings__appdb`) und `if (!builder.Environment.IsDevelopment()) ProductionSettings.Ensure(builder.Configuration);`. Der spätere Aufruf nach `Build()` entfällt; `AuthRateLimit.EnsureNotRaised` bleibt. Prüfen, dass leeres `Admin:InitialEmail` wie fehlend gilt, sonst Test und Korrektur.
- [ ] **Step 4:** Tests grün. `AddKeyPerFile` mit `optional: true` darf unter macOS ohne `/run/secrets` nichts bewirken.

### Task 2: Besucheradresse hinter dem Eingang

**Files:** Create: `src/Api/Operations/TrustedProxy.cs`, `Tests/Api.Tests/ForwardedAddressTests.cs`; Modify: `src/Api/Program.cs`

- [ ] **Step 1: Rote Tests.** Ein `IStartupFilter` setzt `Connection.RemoteIpAddress` aus dem Test-Header `X-Test-Remote` **vor** allem anderen. Factory mit `Proxy:Address=10.0.0.2`, `RateLimit:PermitLimit=1` (Token-Abruf dann 5 je Minute). Anfragen auf `GET /api/auth/antiforgery`:
```csharp
    [Test] public async Task Limit_CountsPerVisitor()
    // Eingang 10.0.0.2, X-Forwarded-For 203.0.113.1: 5 x 204, dann 429. Danach X-Forwarded-For 203.0.113.2: 204.

    [Test] public async Task SpoofedHeader_FromAnotherSource_IsIgnored()
    // Quelle 198.51.100.7 (nicht der Eingang), je Anfrage ein anderes X-Forwarded-For: nach 5 x 204 folgt 429.

    [Test] public async Task OnlyTheLastEntry_FromTheProxy_Counts()
    // Eingang, X-Forwarded-For "1.2.3.4, 203.0.113.1" bzw. "5.6.7.8, 203.0.113.1": gemeinsames Kontingent.
```
Die drei Tests werden mit vollständigem Code geschrieben (Client mit `BaseAddress = https://localhost`, Header je Anfrage über `HttpRequestMessage`).
- [ ] **Step 2: Implementierung.**
```csharp
using System.Net;
using Microsoft.AspNetCore.HttpOverrides;

namespace App.Api.Operations;

public static class TrustedProxy
{
    /// <summary>Angaben zu Adresse und Protokoll gelten nur, wenn sie vom konfigurierten Eingang kommen.</summary>
    public static IServiceCollection AddTrustedProxy(this IServiceCollection services, IConfiguration configuration)
    {
        if (configuration["Proxy:Address"] is not { Length: > 0 } address) return services;
        return services.Configure<ForwardedHeadersOptions>(options =>
        {
            options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
            options.ForwardLimit = 1;
            // Ohne die Voreinstellungen: Auch localhost ist kein Eingang.
            options.KnownProxies.Clear();
            options.KnownIPNetworks.Clear();
            options.KnownProxies.Add(IPAddress.Parse(address));
        });
    }
}
```
In `Program.cs` als **erste** Middleware `app.UseForwardedHeaders();` (ohne Einstellung wirkungslos, weil `ForwardedHeaders` dann `None` ist). Prüfen, dass `ASPNETCORE_FORWARDEDHEADERS_ENABLED` nirgends gesetzt wird.
- [ ] **Step 3:** `Tests/Api.Tests` grün. **Gegenprobe:** `KnownProxies.Clear()` samt `Add` weglassen und `KnownIPNetworks` auf `0.0.0.0/0` → der Fälschungstest rot; wiederherstellen.

### Task 3: Gesundheitsprüfung und Befehle

**Files:** Create: `src/Api/Operations/{HealthPort.cs,DatabaseHealthCheck.cs,Commands.cs}`, `Tests/Api.Tests/OperationsTests.cs`; Modify: `src/Api/Program.cs`

**Interfaces – Produces:** `Health:Port` (im Container 8081). Befehle `dotnet Api.dll migrate` und `dotnet Api.dll healthcheck`, Exitcode 0 oder 1.

- [ ] **Step 1: Rote Tests.** (a) Mit `Health:Port=8081`: Anfrage mit `Connection.LocalPort = 8081` (über denselben `IStartupFilter`, Header `X-Test-Port`) auf `/alive` → 200 `Healthy`; `/health` ohne erreichbare Datenbank → 503, Rumpf genau `Unhealthy`. (b) Auf Port 8080: `/health` → 401 (Fallback-Policy), auch mit Host-Header `…:8081`. (c) `Commands.MigrateAsync` mit unerreichbarer Datenbank (`Host=127.0.0.1;Port=1;…;Timeout=1`) → 1, Ausgabe ohne Passwort. (d) `Commands.CheckAsync` gegen einen geschlossenen Port → 1.
- [ ] **Step 2: Implementierung.**
```csharp
// HealthPort.cs – entscheidet nach dem Anschluss, nicht nach dem Host-Header, den der Aufrufer bestimmt.
public static IApplicationBuilder UseHealthPort(this IApplicationBuilder app, IConfiguration configuration)
{
    if (configuration.GetValue<int?>("Health:Port") is not { } port) return app;
    return app.MapWhen(context => context.Connection.LocalPort == port, branch =>
    {
        branch.UseHealthChecks("/alive", new HealthCheckOptions { Predicate = r => r.Tags.Contains("live") });
        branch.UseHealthChecks("/health");
        branch.Run(context => { context.Response.StatusCode = 404; return Task.CompletedTask; });
    });
}

// DatabaseHealthCheck.cs
public sealed class DatabaseHealthCheck(AppDbContext database) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken ct = default) =>
        await database.Database.CanConnectAsync(ct) ? HealthCheckResult.Healthy() : HealthCheckResult.Unhealthy();
}

// Commands.cs
public static class Commands
{
    /// <summary>Wendet nur die Migrationen an. Eigener Schritt vor dem Start der API.</summary>
    public static async Task<int> MigrateAsync(IConfiguration configuration)
    {
        try
        {
            // Über den Container statt "new": Die Identity-Schemaversion 3 kommt aus den IdentityOptions.
            // Ohne sie entstünde ein anderes Modell als das der Migrationen.
            var services = new ServiceCollection().AddLogging();
            services.AddDbContext<AppDbContext>(o => o.UseNpgsql(configuration.GetConnectionString("appdb")));
            services.AddAccountIdentity();
            await using var provider = services.BuildServiceProvider();
            await using var scope = provider.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<AppDbContext>().Database.MigrateAsync();
            Console.WriteLine("Schema ist aktuell.");
            return 0;
        }
        catch (Exception e)
        {
            // Nur die Art des Fehlers: Meldungen von Treibern können Verbindungsdaten enthalten.
            Console.Error.WriteLine($"Schema konnte nicht aktualisiert werden: {e.GetType().Name}: {SafeMessage(e)}");
            return 1;
        }
    }

    public static async Task<int> CheckAsync(IConfiguration configuration)
    {
        var port = configuration.GetValue<int?>("Health:Port") ?? 8081;
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(3) };
        using var request = new HttpRequestMessage(HttpMethod.Get, $"http://127.0.0.1:{port}/health");
        // Die Hostprüfung der API lässt nur ihre eigenen Namen zu.
        if (Uri.TryCreate(configuration["App:PublicUrl"], UriKind.Absolute, out var url)) request.Headers.Host = url.Host;
        try { return (await http.SendAsync(request)).IsSuccessStatusCode ? 0 : 1; }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException) { return 1; }
    }
}
```
`SafeMessage` gibt bei `PostgresException` `SqlState` und `MessageText` zurück, sonst eine feste Zeile „siehe Datenbank“. **Nachweis:** In Task 6 legt `migrate` das Schema in der leeren Compose-Datenbank an, einschließlich der Passkey-Tabelle `AspNetUserPasskeys` (gibt es nur mit Schemaversion 3); EF meldet dabei keine Modellabweichung. In `Program.cs`: vor allem anderen
```csharp
if (args is ["migrate"] or ["healthcheck"])
{
    var configuration = new ConfigurationBuilder().AddEnvironmentVariables().AddKeyPerFile("/run/secrets", optional: true).Build();
    return args[0] == "migrate" ? await Commands.MigrateAsync(configuration) : await Commands.CheckAsync(configuration);
}
```
am Ende `return 0;`; `AddHealthChecks().AddCheck<DatabaseHealthCheck>("database")`; `app.UseHealthPort(...)` direkt nach `UseForwardedHeaders`.
- [ ] **Step 3:** `Tests/Api.Tests` grün; `dotnet test --project Tests/Api.Tests` zeigt, dass `/health` in Development unverändert antwortet (die Datenbankprüfung darf den vorhandenen Test `Health_IsAnonymous` nicht rot machen: Datenbankprüfung nur registrieren, wenn eine Connection-Zeichenfolge vorliegt).

### Task 4: Versand über den eigenen Mailserver

**Files:** Create: `src/Infrastructure/Mail/SmtpSettings.cs`, `Tests/Infrastructure.Tests/SmtpSettingsTests.cs`; Modify: `SmtpMailSender.cs`

**Interfaces – Produces:** `public static SecureSocketOptions SmtpSettings.Security(IConfiguration, IHostEnvironment)`; `public static (string User, string Password)? SmtpSettings.Credentials(IConfiguration)`.

- [ ] **Step 1: Rote Tests:** Entwicklung ohne Angabe → `None`; außerhalb ohne Angabe → `StartTls` (verlangt STARTTLS, schlägt sonst fehl); `Tls` → `SslOnConnect`; unbekannt → Ausnahme; außerhalb gibt **keine** Angabe `None`, `Auto` oder `StartTlsWhenAvailable`. `Credentials`: beide leer → `null`; beide gesetzt → Paar. `MailFailures.IsTransient(new AuthenticationException())` → `false`.
- [ ] **Step 2: Implementierung** gemäß Interfaces (`switch` ohne weitere Fälle); in `SendAsync` nach `ConnectAsync`:
```csharp
if (SmtpSettings.Credentials(configuration) is var (user, password))
    await client.AuthenticateAsync(user, password, deadline.Token);
```
`client.CheckCertificateRevocation` bleibt unverändert (`true`). Keine eigene Zertifikatsprüfung, kein Callback.
- [ ] **Step 3:** `Tests/Infrastructure.Tests` grün, vorhandene Mailtests unverändert.

### Task 5: Container und Zusammenstellung

**Files:** Create: `.dockerignore`, `deploy/{compose.yaml,.env.example,api.Dockerfile,api-entrypoint.sh,web.Dockerfile,nginx.conf.template}`

- [ ] **Step 1:** `.dockerignore` (verhindert Geheimnisse und Ballast im Build-Kontext): `**/bin`, `**/obj`, `**/node_modules`, `**/dist`, `**/.angular`, `.certs`, `.git`, `**/.env`, `**/.env.*`, `**/*.pem`, `**/*.key`, `**/*.pfx`, `**/appsettings.*.local.json`, `TestResults`, `Tests`, `.claude`, `.aspire`.
- [ ] **Step 2: `deploy/api.Dockerfile`** (Images mit den Digests aus der Tabelle):
```dockerfile
FROM mcr.microsoft.com/dotnet/sdk:11.0@sha256:2794448a07118a6eaf00f29ab5d2bf44928517ce5ff86505a63a69230374f599 AS build
WORKDIR /source
COPY global.json Directory.Build.props Directory.Packages.props ./
COPY src/ src/
RUN dotnet publish src/Api/Api.csproj -c Release -o /app /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:11.0@sha256:ca396ece3f2a2e62c7a03f1d7d710b8bc7e8c9dea5597d091178d9f5bfca13f0
WORKDIR /app
COPY --from=build /app .
COPY --chmod=0755 deploy/api-entrypoint.sh /usr/local/bin/api-entrypoint
# Damit ein neues Volume dem Benutzer der Anwendung gehört.
RUN mkdir -p /var/lib/app/keys && chown $APP_UID /var/lib/app/keys
USER $APP_UID
ENV ASPNETCORE_ENVIRONMENT=Production ASPNETCORE_HTTP_PORTS="8080;8081" Health__Port=8081
ENTRYPOINT ["api-entrypoint"]
```
`deploy/api-entrypoint.sh`:
```sh
#!/bin/sh
set -eu
# Interne Zertifizierungsstelle zusätzlich zu den Systemzertifikaten vertrauen (etwa für den Mailserver).
if [ -s /run/ca/ca.crt ]; then
  cat /etc/ssl/certs/ca-certificates.crt /run/ca/ca.crt > /tmp/ca-bundle.crt
  export SSL_CERT_FILE=/tmp/ca-bundle.crt
fi
exec dotnet /app/Api.dll "$@"
```
- [ ] **Step 3: `deploy/web.Dockerfile`:**
```dockerfile
FROM node:24-alpine@sha256:116b800c3754b440ee0aa3ed2f20f5bf3d99a554bfd9adeea09ea8017f6e85f5 AS build
WORKDIR /source
COPY package.json package-lock.json ./
COPY src/web/package.json src/web/
RUN npm ci
COPY src/web/ src/web/
RUN npm run build:web

FROM nginxinc/nginx-unprivileged:stable-alpine@sha256:f5116ed4606f3eb015dd4a8e28cb9b351476dc0ad4bc6e9f93b19cec130cdf03
COPY --from=build /source/src/web/dist/web/browser/ /usr/share/nginx/html/
COPY deploy/nginx.conf.template /etc/nginx/templates/default.conf.template
```
`deploy/nginx.conf.template` (`${PUBLIC_HOST}`, `${PUBLIC_URL}` ersetzt das Image beim Start; `NGINX_ENVSUBST_FILTER=^PUBLIC_`, damit `$host` und andere nginx-Variablen bleiben):
```nginx
server_tokens off;

# Fremde Hostnamen werden nicht bedient.
server { listen 8080 default_server; return 444; }
server { listen 8443 ssl default_server; ssl_reject_handshake on; }

server {
  listen 8080;
  server_name ${PUBLIC_HOST};
  return 301 ${PUBLIC_URL}$request_uri;
}

server {
  listen 8443 ssl;
  server_name ${PUBLIC_HOST};
  ssl_certificate /run/secrets/tls.crt;
  ssl_certificate_key /run/secrets/tls.key;
  ssl_protocols TLSv1.2 TLSv1.3;
  client_max_body_size 64k;
  root /usr/share/nginx/html;

  location /api/ {
    proxy_pass http://api:8080;
    proxy_set_header Host $host;
    # Überschreiben statt anhängen: Angaben der Besucher zählen nicht.
    proxy_set_header X-Forwarded-For $remote_addr;
    proxy_set_header X-Forwarded-Proto https;
    proxy_set_header X-Forwarded-Host "";
    proxy_set_header Forwarded "";
  }

  location = /index.html { add_header Cache-Control "no-cache"; }
  location ~* \.(js|css)$ {
    add_header Cache-Control "public, max-age=31536000, immutable";
    try_files $uri =404;
  }
  location / { add_header Cache-Control "no-cache"; try_files $uri /index.html; }
}
```
`theme-init.js` hat keinen Hash im Namen: eigener `location = /theme-init.js { add_header Cache-Control "no-cache"; }` vor der Regel für `.js`.
- [ ] **Step 4: `deploy/compose.yaml`:**
```yaml
name: app-prod

x-api: &api
  image: app-api
  build: { context: .., dockerfile: deploy/api.Dockerfile }
  environment: &api-environment
    App__PublicUrl: ${PUBLIC_URL:?PUBLIC_URL fehlt}
    Passkeys__ServerDomain: ${PASSKEY_DOMAIN:?PASSKEY_DOMAIN fehlt}
    AllowedHosts: ${PUBLIC_HOST:?PUBLIC_HOST fehlt}
    Smtp__Endpoint: ${SMTP_ENDPOINT:?SMTP_ENDPOINT fehlt}
    Smtp__From: ${SMTP_FROM:?SMTP_FROM fehlt}
    Smtp__Security: ${SMTP_SECURITY:-StartTls}
    Smtp__User: ${SMTP_USER:-}
    Admin__InitialEmail: ${ADMIN_INITIAL_EMAIL:-}
    DataProtection__KeysPath: /var/lib/app/keys
    Proxy__Address: ${PROXY_ADDRESS:-172.30.0.10}
  secrets: [ConnectionStrings__appdb, Smtp__Password]
  volumes:
    - ${CA_DIR:-./no-ca}:/run/ca:ro

services:
  db:
    image: postgres:18.6@sha256:e3d24f6906d0760bf4da0dae872415391ededefad23fd471c47dc53b0ddf3c42
    restart: unless-stopped
    environment: { POSTGRES_DB: appdb, POSTGRES_PASSWORD_FILE: /run/secrets/postgres_password }
    secrets: [postgres_password]
    volumes: [db:/var/lib/postgresql]
    networks: [data]
    healthcheck: { test: [CMD, pg_isready, -U, postgres, -d, appdb], interval: 3s, retries: 20 }

  migrate:
    <<: *api
    command: [migrate]
    restart: "no"
    networks: [data]
    depends_on: { db: { condition: service_healthy } }

  api:
    <<: *api
    restart: unless-stopped
    volumes:
      - ${CA_DIR:-./no-ca}:/run/ca:ro
      - keys:/var/lib/app/keys
    networks: [data, edge]
    depends_on:
      db: { condition: service_healthy }
      migrate: { condition: service_completed_successfully }
    healthcheck:
      test: [CMD, dotnet, /app/Api.dll, healthcheck]
      interval: 5s
      retries: 20
      start_period: 10s

  web:
    image: app-web
    build: { context: .., dockerfile: deploy/web.Dockerfile }
    restart: unless-stopped
    environment: { PUBLIC_HOST: "${PUBLIC_HOST}", PUBLIC_URL: "${PUBLIC_URL}", NGINX_ENVSUBST_FILTER: "^PUBLIC_" }
    secrets: [tls.crt, tls.key]
    ports: ["${HTTP_PORT:-80}:8080", "${HTTPS_PORT:-443}:8443"]
    networks:
      edge: { ipv4_address: "${PROXY_ADDRESS:-172.30.0.10}" }
    depends_on: { api: { condition: service_healthy } }

networks:
  data: { internal: true }
  edge:
    ipam: { config: [{ subnet: "${EDGE_SUBNET:-172.30.0.0/24}" }] }

volumes: { db: {}, keys: {} }

secrets:
  postgres_password: { file: "${SECRETS_DIR:?SECRETS_DIR fehlt}/postgres_password" }
  ConnectionStrings__appdb: { file: "${SECRETS_DIR}/ConnectionStrings__appdb" }
  Smtp__Password: { file: "${SECRETS_DIR}/Smtp__Password" }
  tls.crt: { file: "${SECRETS_DIR}/tls.crt" }
  tls.key: { file: "${SECRETS_DIR}/tls.key" }
```
`deploy/no-ca/.gitkeep` anlegen. `.env.example` nennt jede Variable mit Beispielnamen unter `intern.example` und erklärt die fünf Dateien in `SECRETS_DIR` samt Leserechten (die Prozesse laufen als Benutzer 1654 bzw. 101) – **ohne Werte für Geheimnisse**.
- [ ] **Step 5:** `docker compose -f deploy/compose.yaml --env-file deploy/.env.example config -q` fehlerfrei; Images bauen (`docker compose … build`). Prüfen: in beiden Images keine Schlüsseldateien und keine `.env` (`find / -xdev \( -name '*.key' -o -name '*.pfx' -o -name '.env' \)` im Container, Systemzertifikate ausgenommen); `docker history` ohne Geheimnisse.

### Task 6: Betriebstests

**Files:** Create: `Tests/Deployment/{Deployment.csproj,Stack.cs,TestAuthority.cs,StackTests.cs,MailTests.cs,compose.test.yaml}`; Modify: `Tests/spec-coverage.md`

`Deployment.csproj` wie `Api.Tests` (nur TUnit), bindet `../Specs/Support/Totp.cs` als verlinkte Datei ein.

- `TestAuthority` erzeugt mit `System.Security.Cryptography.X509Certificates.CertificateRequest` eine CA und davon signierte Zertifikate für `app.test` und `mail` (mit Subject Alternative Name und Server-Authentifizierung), schreibt PEM-Dateien in einen temporären Ordner.
- `Stack` (einmal je Lauf): Zufallspasswörter, `SECRETS_DIR`, `CA_DIR`, `.env` im temporären Ordner; `docker compose -p app-prod-test -f deploy/compose.yaml -f Tests/Deployment/compose.test.yaml --env-file … up -d --build --wait`; freie Ports für HTTP/HTTPS und die Mailpit-Oberfläche; eigenes Subnetz `172.31.199.0/24`; am Ende `down -v` **nur für `app-prod-test`** und Ordner löschen. Prüft vor `down -v`, dass der Projektname genau `app-prod-test` ist.
- `compose.test.yaml`: Dienst `mail` (`axllent/mailpit:v1.34.0`) im Netz `edge` mit `MP_SMTP_TLS_CERT`, `MP_SMTP_TLS_KEY`, `MP_SMTP_REQUIRE_STARTTLS=true`, `MP_SMTP_AUTH_FILE`; Oberfläche veröffentlicht.
- HTTP-Client: `SocketsHttpHandler` mit `ConnectCallback` auf `127.0.0.1` für `app.test`; TLS-Prüfung mit `X509Chain` und `CustomTrustStore` **nur mit der Test-CA**, Namensprüfung bleibt (`sslPolicyErrors` mit `RemoteCertificateNameMismatch` → Ablehnung). Cookies und Antiforgery wie `ApiClient` in den Specs. Bei 429 wartet der Test (das Limit lässt sich außerhalb von Development nicht erhöhen).
- Alle Tests `[NotInParallel]`; Tests, die Einstellungen ändern oder Dienste stoppen, stellen den Ausgangszustand wieder her.

| Scenario (Spec) | Test | Prüft |
|---|---|---|
| Anwendung im Zielbetrieb starten | `StackTests.Start_AccountCanBeCreatedConfirmedAndSignedIn` | `GET /` liefert die Oberfläche über HTTPS, `/profile` ebenfalls `index.html`; registrieren, Link aus Mailpit, bestätigen, anmelden, `me` |
| Von außen ist nur der Eingang erreichbar | `StackTests.OnlyTheEntryIsReachable` | `docker compose port` für `db`, `api` leer; `/health` und `/alive` über den Eingang liefern `index.html`, nie `Healthy` |
| Anfrage ohne Verschlüsselung | `StackTests.PlainRequest_IsRedirected` | HTTP → 301 auf `PUBLIC_URL` samt Pfad; fremder Host-Header → Verbindung ohne Antwort; TLS 1.1 wird abgelehnt (über die nginx-Einstellung im laufenden Container belegt, falls der Client TLS 1.1 nicht mehr anbietet) |
| Daten überstehen neu erstellte Container | `StackTests.AccountWithTwoFactor_SurvivesNewContainers` | 2FA einrichten, `up -d --force-recreate --wait`, mit TOTP anmelden |
| Schema vor dem ersten Start anlegen | `StackTests.SchemaIsApplied_BeforeTheApiStarts` | `migrate` mit Exitcode 0 beendet, Startzeit der API danach; Tabelle `AspNetUserPasskeys` vorhanden; erneuter Lauf Exitcode 0 |
| Aktualisierung des Schemas scheitert | `StackTests.FailedSchemaStep_KeepsTheApiStopped` | eigenes Projekt-Overlay mit falschem Datenbankpasswort in der Verbindung: `up --wait` scheitert, `api` läuft nicht, Ausgabe ohne Passwort. Eigener Projektname `app-prod-test-fail`, danach `down -v` |
| Selbst angegebene Besucheradresse | `StackTests.SpoofedVisitorAddress_DoesNotLiftTheLimit` | bis 429, dann mit wechselndem `X-Forwarded-For` weiter 429 |
| Datenbank ist nicht erreichbar | `StackTests.StoppedDatabase_MakesTheApiNotReady` | `stop db`; im API-Container `healthcheck` Exitcode 1, `/alive` 200 (per `docker compose exec api dotnet /app/Api.dll healthcheck` und Logs); danach `start db` |
| Versand mit Anmeldung am Mailserver | `MailTests.Mail_IsDelivered_WithEncryptionAndSignIn` | Bestätigungsmail kommt an Mailpit mit STARTTLS-Pflicht und Anmeldung an |
| Mailserver ohne Verschlüsselung | `MailTests.ServerWithoutEncryption_GetsNothing` | Mailpit ohne TLS: keine Nachricht, Fehler im API-Log |
| Falsche Zugangsdaten zum Mailserver | `MailTests.WrongCredentials_AreLoggedWithoutPassword` | falsche Passwortdatei: keine Nachricht, Log nennt Authentifizierungsfehler, enthält weder richtiges noch falsches Passwort |
| Widerrufenes Zertifikat des Mailservers | `MailTests.RevokedCertificate_GetsNothing` | Mailpit mit gesperrtem Zertifikat: keine Nachricht, Log nennt „certificate revoked“ |
| Sperrliste ist nicht abrufbar | `MailTests.MissingRevocationList_GetsNothing` | Dienst `crl` gestoppt, API neu erstellt: keine Nachricht, Log nennt „unable to get certificate CRL“ |

**Ergänzung nach dem Haltepunkt (Entscheidung „Mit Sperrliste“, 2026-11-27):** `TestAuthority` nennt in jedem Zertifikat eine Sperrliste (`http://crl:8080/ca.crl`), die der Testdienst `crl` (das schon genehmigte nginx-Image) ausliefert. Der Dienst `revokedmail` nutzt ein gesperrtes Zertifikat. Keine neuen Pakete oder Downloads. Die Prüfung im Code bleibt unverändert. Die zwei zusätzlichen Scenarios stehen in der Spec; beide Tests waren zuerst rot (ohne Eintrag auf der Liste beziehungsweise bei laufendem Dienst `crl`).

In `Tests/spec-coverage.md` 18 Zeilen: die obigen 13 und aus `Tests/Api.Tests`: „Pflichteinstellung fehlt“ → `MissingSettings_StopTheStart`, „IP-Adresse als öffentliche Adresse“ → `IpAddress_StopsTheStart`, „Passkey-Domain passt nicht zur Adresse“ → `ForeignPasskeyDomain_StopsTheStart`, „Unvollständige Zugangsdaten zum Mailserver“ → `IncompleteMailCredentials_StopTheStart`, „Begrenzung gilt je Besucher“ → `ForwardedAddressTests.cs`, `Limit_CountsPerVisitor`.

- [ ] **Step 1:** Tests schreiben (vollständiger Code, kein Überspringen ohne Docker: fehlt Docker, schlagen sie fehl). Zuerst gegen eine absichtlich unvollständige Zusammenstellung rot sehen: `web` ohne `location /api/`.
- [ ] **Step 2: Haltepunkt interne CA.** `Mail_IsDelivered_…` benutzt eine CA **ohne** Sperrlisten, wie viele interne CAs. Scheitert der Versand an der Widerrufsprüfung (`SslHandshakeException` mit Widerrufsstatus), **anhalten und fragen**: Möglich sind eine CA mit Sperrliste (Anforderung an den Betrieb) oder eine Einstellung, die die Widerrufsprüfung abschaltet (schwächt den Schutz; nur mit Zustimmung). Scheitert `SSL_CERT_FILE` selbst, ebenfalls anhalten.
- [ ] **Step 3:** `dotnet test --project Tests/Deployment` grün. **Gegenproben:** (a) in nginx `X-Forwarded-For $proxy_add_x_forwarded_for` → prüfen, ob der Fälschungstest rot wird; bleibt er wegen `ForwardLimit = 1` grün, ist das zu notieren (zweite Schutzschicht); dann zusätzlich in `TrustedProxy` `ForwardLimit = 2` und `KnownIPNetworks 0.0.0.0/0` → rot. (b) `keys`-Volume aus `compose.yaml` entfernen → „Daten überstehen“ rot. Alles wiederherstellen und mit `git diff` prüfen.
- [ ] **Step 4:** `docker compose -p app-prod-test ps -a` und `docker volume ls` zeigen keine Reste; `app-postgres-data` ist noch vorhanden.

### Task 7: Prüfskript, Doku, Abschluss

**Files:** Create: `scripts/verify.sh`; Modify: `README.md`, `docs/security/production-checklist.md`, `.claude/skills/devops-agent/SKILL.md`, `docs/adr/0008-zielbetrieb-mit-compose.md` (neu), Spec, dieser Plan

- [ ] **Step 1: `scripts/verify.sh`** (`set -euo pipefail`, aus dem Repository-Wurzelordner): `aspire stop --non-interactive` falls vorhanden, `dotnet build App.slnx`, `dotnet test --solution App.slnx`, `npm run test:web`, `npm run build:web`, `dotnet test --project Tests/Deployment`. Ausgabe am Ende: eine Zeile je Schritt.
- [ ] **Step 2:** ADR 0008 (Compose statt Anbieterdienst, Migration als eigener Schritt, nginx als Eingang, Vertrauen nur in eine Adresse, verworfen laut Spec). README-Abschnitt „Zielbetrieb“: Voraussetzungen (DNS-Name, Zertifikat, Vertrauen auf den Geräten, Mailserver), Dateien, Start, Aktualisieren, Admin-Einrichtung, deutlicher Hinweis **„noch nicht produktionsreif (Etappen 2 bis 4 offen)“**. Checkliste: Erledigtes mit Verweis markieren, Rest nach Etappen ordnen. Spec: Status und DoD.
- [ ] **Step 3: Entwicklung unverändert.** `aspire start` mit dem vorhandenen Volume, API healthy, `admin@example.test` unverändert (nur lesend: bestätigt, Passkeys, Rolle, nicht gesperrt), danach `aspire stop`.
- [ ] **Step 4:** `scripts/verify.sh` zweimal vollständig grün. **Commits:** `feat: run the application in containers for production` (Code, Betrieb, Tests, Spec) und `docs: record stage 16 results`.

## Was danach offen bleibt
- **Nicht produktionsreif:** Etappen 2 (Härtung), 3 (Zustellung), 4 (Sicherung, Logs, Handbuch, Last).
- Die Datenbankverbindung im internen Container-Netz ist unverschlüsselt; die Data-Protection-Schlüssel liegen unverschlüsselt im Volume.
- Die Oberfläche hat noch keine Content-Security-Policy und kein HSTS.
- Passkeys im Zielbetrieb sind nur mit echtem Gerät und einem vertrauten Zertifikat prüfbar (manuell).
- Auf Docker Desktop sieht der Eingang nicht die echten Besucheradressen; „Begrenzung je Besucher“ ist deshalb an der API getestet, nicht an der Zusammenstellung. Auf einem Linux-Server nachprüfen.
- Gebaut und getestet nur auf linux/arm64. Für einen amd64-Server die Images dort bauen und `verify.sh` erneut ausführen; die Digests sind die der Mehrplattform-Images.
- Ohne CI gilt die Projektregel „PR mit grüner CI“ weiterhin nicht.

## Ergebnisse (2026-11-27)
`scripts/verify.sh` lief zweimal hintereinander vollständig grün: je 535 Tests aus `App.slnx`, 176 Frontend-Tests, Frontend-Build und 13 Betriebstests. Danach gab es keine `app-prod`-Container oder -Volumes; `app-postgres-data` ist vorhanden. `aspire start` lief mit dem vorhandenen Volume, `admin@example.test` war unverändert (nur gelesen).

**Haltepunkt:** Ohne abrufbare Sperrliste scheiterte der Versand (`unable to get certificate CRL`), das Vertrauen in die interne CA wirkte laut Log. Entscheidung „Mit Sperrliste“. Der Versand mit Sperrliste, die Ablehnung eines widerrufenen Zertifikats und die Ablehnung ohne abrufbare Liste sind getestet. Zwischenzertifikate kommen in den Tests nicht vor.

**Gegenproben:**
- (a) Nur nginx hängt `X-Forwarded-For` an: Der Fälschungstest blieb grün (zweite Schutzschicht durch `ForwardLimit = 1` und die eine bekannte Adresse). Zusätzlich `ForwardLimit = 2` und alle Netze bekannt: rot.
- (b) Ohne Volume `keys`: „Daten überstehen“ rot (Anmeldung mit 2FA endet mit 500).
- `KnownIPNetworks 0.0.0.0/0` allein in `ForwardedAddressTests`: Fälschungstest rot.
- Alle Eingriffe wurden zurückgesetzt und verglichen.

**Abweichungen:**
- nginx löst den Namen der API laufend auf (`resolver` und Variable), sonst blieb nach dem Neuerstellen die alte Adresse.
- Der automatische Adressbereich (`ip_range`) spart die feste Adresse des Eingangs aus.
- Eigene Regel ohne dauerhaften Cache für `/theme-init.js`.
- Vorhandene Production-Tests brauchten vollständige Einstellungen (`ProductionDefaults`).
- Der Test „Falsche Zugangsdaten“ war zunächst zu Unrecht grün, weil auch der Zertifikatsfehler „AuthenticationException“ enthält. Er verlangt jetzt den Typnamen mit Namensraum.
- 13 statt 11 Betriebstests und 18 statt 16 Zeilen in `spec-coverage.md` (zwei Scenarios zur Sperrliste).

**Offen:** nur arm64 getestet; echte Besucheradressen auf einem Linux-Server, Passkeys im Zielbetrieb und die Sperrliste der CA des Betriebs sind nicht geprüft. Beim `npm ci` im Image warnt npm, dass für 4 Pakete Installationsskripte noch nicht freigegeben sind; der Build gelingt. Die Etappen 2 bis 4 sind offen.

Vom User abgenommen am 2026-11-27; die Spec ist archiviert.
