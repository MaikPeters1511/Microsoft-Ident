# Grundgerüst (Plan 1 von 7) Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Ein Startbefehl bringt PostgreSQL, Mailpit, eine standardmäßig abgesicherte API und eine leere Angular-App mit Bootstrap 6 lauffähig hoch.

**Architecture:** Aspire-17-AppHost orchestriert Container, API und Angular-Dev-Server. Der Dev-Server leitet `/api` an die API weiter (eine Origin). Die vier Schichten Domain, Application, Infrastructure, Api werden mit ihren Abhängigkeitsrichtungen angelegt.

**Tech Stack:** .NET 11, C# 15, Aspire 17.0.0, TUnit 1.87.12, Reqnroll.TUnit 3.3.4, Angular 22.3, TypeScript 6.0, Bootstrap 6.0.0-alpha.2

**Spec:** `UserStories/account-authentication.openspec.md` (Requirement „Lokale Orchestrierung“, Tasks 1 und 2)

## Roadmap
| Plan | Inhalt | Spec-Tasks |
|---|---|---|
| 1 (dieser) | ADRs, Grundgerüst | 1, 2 |
| 2 | Oberflächengerüst (Sprache, Theme), Registrierung, Bestätigung | 3, 4 |
| 3 | Anmeldung, Sitzung, Wiederherstellung | 5, 6 |
| 4 | Profil, 2FA | 7, 8 |
| 5 | Passkeys | 9 |
| 6 | Rollen, Administration | 10 |
| 7 | Barrierefreiheit, E2E, Security-Review, Doku | 11–13 |

Jeder Folgeplan wird nach Abschluss des vorherigen geschrieben.

## Global Constraints
- Branch `feature/account-authentication`; Conventional Commits mit englischer Beschreibung.
- `net11.0`; C# 15 ohne `LangVersion preview`; Warnungen sind Fehler.
- Paketversionen nur in `Directory.Packages.props`.
- Alle Tests liegen unter `Tests/`.
- Endpoints sind standardmäßig geschützt; anonym nur explizit.
- Keine Secrets im Repository; `.certs/` ist ignoriert.
- Keine hardcodierten sichtbaren Texte ab Plan 2; Plan 1 zeigt nur den Produktnamen `App`.
- `bootstrap` exakt `6.0.0-alpha.2`; TypeScript `~6.0`.
- Downloads nur wie in „Voraussetzungen“ freigegeben.

## Voraussetzungen (Freigabe durch den User nötig)
| Download | Quelle | Größe |
|---|---|---|
| Aspire CLI 17.0.0 inkl. Bundle (Update des globalen .NET-Tools von 13.6.5) | nuget.org / aspire.dev | CLI-Paket 168 MB, Bundle zusätzlich, Größe unbekannt |
| `TUnit` 1.87.12, `Reqnroll.TUnit` 3.3.4, `Aspire.Hosting.Testing` 17.0.0, `Microsoft.AspNetCore.Mvc.Testing` 11.0.0 samt Abhängigkeiten | nuget.org | wenige MB bis einige zehn MB (Schätzung) |
| Image `axllent/mailpit:v1.34.0` | Docker Hub | ca. 15 MB |
| Image PostgreSQL in der von Aspire 17 vorgegebenen Version, falls nicht lokal (vorhanden: 18.3, 18.6) | Docker Hub | ca. 250 MB komprimiert (Schätzung) |
| npm: `@angular/*` 22.3, `bootstrap` 6.0.0-alpha.2, `@floating-ui/dom`, Build- und Testwerkzeuge | npmjs.org | einige hundert MB in `node_modules` (Schätzung) |

---

### Task 1: Architecture Decision Records

**Files:** Create `docs/adr/0001-cookie-sitzung.md`, `0002-passkeys-und-wiederherstellung.md`, `0003-i18n-transloco.md`, `0004-bootstrap-6-alpha.md`, `0005-rollen-und-starke-anmeldung.md`

**Interfaces:** Produces die verbindlichen Entscheidungen für alle Folgepläne.

- [x] **Step 1:** Jede Datei mit den Abschnitten `# NNNN – Titel`, `Status: angenommen (2026-11-25)`, `## Kontext`, `## Entscheidung`, `## Konsequenzen` anlegen. Inhalt:

| ADR | Kontext | Entscheidung | Konsequenzen |
|---|---|---|---|
| 0001 | Same-Origin-SPA; Tokens im Browser-Speicher sind per XSS lesbar | ASP.NET-Core-Identity-Cookie: HttpOnly, Secure, SameSite=Strict, 8 h gleitend; kein JWT | Antiforgery auf allen zustandsändernden Requests; Dev-Proxy bzw. Reverse Proxy nötig; Nicht-Browser-Clients brauchen eigenes ADR |
| 0002 | Passkeys sind an die Relying-Party-ID gebunden; Geräte gehen verloren | `ServerDomain` aus Konfiguration (lokal `localhost`), UV und Resident Key `required`; Passwort bleibt Pflicht, Wiederherstellung per E-Mail ändert weder Passkeys noch 2FA; Passkey ersetzt den zweiten Faktor | Domainwechsel macht Passkeys unbrauchbar; Attestation wird nicht geprüft |
| 0003 | Sprache muss zur Laufzeit wechseln; `@angular/localize` übersetzt zur Build-Zeit | `@jsverse/transloco` 8.4 (Peer `@angular/core >=16`) | Zusätzliche Abhängigkeit; Verträglichkeit mit Angular 22 wird in Plan 2 durch Build und Tests belegt, sonst ADR ersetzen |
| 0004 | Gewünscht ist Bootstrap 6; stabil ist nur 5.3 | `6.0.0-alpha.2` exakt gepinnt, ohne `ng-bootstrap` | Brüche bis zur Beta möglich; Browser ab Chrome/Edge 138, Firefox 147, Safari 26 |
| 0005 | Admin-Funktionen sind besonders schützenswert | Feste Rollen Benutzer/Administrator; Admin nur mit Passkey oder Passwort + zweitem Faktor; erster Admin über `Admin:InitialEmail`; administrative Sperre getrennt von automatischer Sperre | Policy prüft Rolle, Methode und Aktualität serverseitig; Verlust aller Faktoren des einzigen Admins ist nicht über die UI behebbar |

- [x] **Step 2: Commit** `docs(adr): record auth, i18n and UI decisions`

### Task 2: Solution mit standardmäßig abgesicherter API

**Files:**
- Create: `global.json`, `Directory.Build.props`, `Directory.Packages.props`, `App.slnx`, `src/{Domain,Application,Infrastructure,Api,ServiceDefaults}/*.csproj`, `src/Api/Program.cs`, `src/ServiceDefaults/Extensions.cs`
- Test: `Tests/Api.Tests/Api.Tests.csproj`, `Tests/Api.Tests/SecureByDefaultTests.cs`

**Interfaces:** Produces `builder.AddServiceDefaults()`, `app.MapDefaultEndpoints()`, `public partial class Program`, Endpoint `GET /health`.

- [x] **Step 1:** `global.json`, `Directory.Build.props`, `Directory.Packages.props`:

```json
{
  "sdk": { "version": "11.0.100", "rollForward": "latestFeature" },
  "test": { "runner": "Microsoft.Testing.Platform" }
}
```
```xml
<Project>
  <PropertyGroup>
    <TargetFramework>net11.0</TargetFramework>
    <Nullable>enable</Nullable>
    <ImplicitUsings>enable</ImplicitUsings>
    <TreatWarningsAsErrors>true</TreatWarningsAsErrors>
  </PropertyGroup>
</Project>
```
```xml
<Project>
  <PropertyGroup><ManagePackageVersionsCentrally>true</ManagePackageVersionsCentrally></PropertyGroup>
  <ItemGroup>
    <PackageVersion Include="Aspire.Hosting.AppHost" Version="17.0.0" />
    <PackageVersion Include="Aspire.Hosting.Dotnet" Version="17.0.0" />
    <PackageVersion Include="Aspire.Hosting.PostgreSQL" Version="17.0.0" />
    <PackageVersion Include="Aspire.Hosting.JavaScript" Version="17.0.0" />
    <PackageVersion Include="Aspire.Hosting.Testing" Version="17.0.0" />
    <PackageVersion Include="Microsoft.Extensions.Http.Resilience" Version="11.0.0" />
    <PackageVersion Include="Microsoft.Extensions.ServiceDiscovery" Version="11.0.0" />
    <PackageVersion Include="OpenTelemetry.Extensions.Hosting" Version="1.21.0" />
    <PackageVersion Include="OpenTelemetry.Exporter.OpenTelemetryProtocol" Version="1.21.0" />
    <PackageVersion Include="OpenTelemetry.Instrumentation.AspNetCore" Version="1.21.0" />
    <PackageVersion Include="OpenTelemetry.Instrumentation.Http" Version="1.21.0" />
    <PackageVersion Include="OpenTelemetry.Instrumentation.Runtime" Version="1.21.0" />
    <PackageVersion Include="TUnit" Version="1.87.12" />
    <PackageVersion Include="Reqnroll.TUnit" Version="3.3.4" />
    <PackageVersion Include="Microsoft.AspNetCore.Mvc.Testing" Version="11.0.0" />
  </ItemGroup>
</Project>
```

- [x] **Step 2:** Projekte erzeugen. `Domain`, `Application`, `Infrastructure`, `ServiceDefaults`: `Sdk="Microsoft.NET.Sdk"`; `Api`: `Sdk="Microsoft.NET.Sdk.Web"`. Referenzen: `Application → Domain`, `Infrastructure → Application`, `Api → Application, Infrastructure, ServiceDefaults`. `Domain` hat keine Referenzen und keine Pakete.

`ServiceDefaults.csproj`:
```xml
<Project Sdk="Microsoft.NET.Sdk">
  <ItemGroup>
    <FrameworkReference Include="Microsoft.AspNetCore.App" />
    <PackageReference Include="Microsoft.Extensions.Http.Resilience" />
    <PackageReference Include="Microsoft.Extensions.ServiceDiscovery" />
    <PackageReference Include="OpenTelemetry.Extensions.Hosting" />
    <PackageReference Include="OpenTelemetry.Exporter.OpenTelemetryProtocol" />
    <PackageReference Include="OpenTelemetry.Instrumentation.AspNetCore" />
    <PackageReference Include="OpenTelemetry.Instrumentation.Http" />
    <PackageReference Include="OpenTelemetry.Instrumentation.Runtime" />
  </ItemGroup>
</Project>
```

- [x] **Step 3: Failing Test** `Tests/Api.Tests` (`OutputType Exe`, Pakete `TUnit`, `Microsoft.AspNetCore.Mvc.Testing`, Referenz `src/Api`):

```csharp
using System.Net;
using Microsoft.AspNetCore.Mvc.Testing;

namespace App.Api.Tests;

public class SecureByDefaultTests
{
    [Test]
    public async Task UnknownEndpoint_WithoutSession_IsUnauthorized()
    {
        await using var factory = new WebApplicationFactory<Program>();
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/api/anything");

        await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.Unauthorized);
    }

    [Test]
    public async Task Health_IsAnonymous()
    {
        await using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(
            b => b.UseSetting("environment", "Development"));
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/health");

        await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.OK);
    }
}
```

- [x] **Step 4:** Run `dotnet test --project Tests/Api.Tests`. Expected: FAIL (`Program` bzw. Endpoints fehlen).
- [x] **Step 5:** `src/ServiceDefaults/Extensions.cs`:

```csharp
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Logging;
using OpenTelemetry;
using OpenTelemetry.Metrics;
using OpenTelemetry.Trace;

namespace Microsoft.Extensions.Hosting;

public static class Extensions
{
    public static IHostApplicationBuilder AddServiceDefaults(this IHostApplicationBuilder builder)
    {
        builder.Logging.AddOpenTelemetry(o => { o.IncludeFormattedMessage = true; o.IncludeScopes = true; });
        builder.Services.AddOpenTelemetry()
            .WithMetrics(m => m.AddAspNetCoreInstrumentation().AddHttpClientInstrumentation().AddRuntimeInstrumentation())
            .WithTracing(t => t.AddSource(builder.Environment.ApplicationName)
                .AddAspNetCoreInstrumentation().AddHttpClientInstrumentation());
        if (!string.IsNullOrWhiteSpace(builder.Configuration["OTEL_EXPORTER_OTLP_ENDPOINT"]))
            builder.Services.AddOpenTelemetry().UseOtlpExporter();

        builder.Services.AddHealthChecks().AddCheck("self", () => HealthCheckResult.Healthy(), ["live"]);
        builder.Services.AddServiceDiscovery();
        builder.Services.ConfigureHttpClientDefaults(http =>
        {
            http.AddStandardResilienceHandler();
            http.AddServiceDiscovery();
        });
        return builder;
    }

    public static WebApplication MapDefaultEndpoints(this WebApplication app)
    {
        if (app.Environment.IsDevelopment())
        {
            app.MapHealthChecks("/health").AllowAnonymous();
            app.MapHealthChecks("/alive", new HealthCheckOptions { Predicate = r => r.Tags.Contains("live") }).AllowAnonymous();
        }
        return app;
    }
}
```

`src/Api/Program.cs` (Plan 3 ersetzt das Cookie-Schema durch Identity):

```csharp
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;

var builder = WebApplication.CreateBuilder(args);
builder.AddServiceDefaults();
builder.Services.AddProblemDetails();
builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options => options.Events.OnRedirectToLogin = context =>
    {
        context.Response.StatusCode = StatusCodes.Status401Unauthorized;
        return Task.CompletedTask;
    });
builder.Services.AddAuthorizationBuilder()
    .SetFallbackPolicy(new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());

var app = builder.Build();
app.UseExceptionHandler();
app.UseHttpsRedirection();
app.UseAuthentication();
app.UseAuthorization();
app.MapDefaultEndpoints();
app.Run();

public partial class Program;
```

- [x] **Step 6:** Run `dotnet test --project Tests/Api.Tests`. Expected: 2 bestanden. `dotnet build App.slnx`: 0 Warnungen.
- [x] **Step 7: Commit** `feat: add solution skeleton with secure-by-default api`

### Task 3: AppHost mit PostgreSQL, Mailpit und API

**Files:**
- Create: `src/AppHost/AppHost.csproj`, `src/AppHost/Program.cs`, `src/AppHost/AppHostMarker.cs`, `src/AppHost/Properties/launchSettings.json`
- Test: `Tests/Specs/Specs.csproj`, `Tests/Specs/Features/LokaleOrchestrierung.feature`, `Tests/Specs/Steps/OrchestrationSteps.cs`

**Interfaces:** Produces Ressourcennamen `postgres`, `appdb`, `mailpit` (Endpoints `smtp`, `ui`), `api`; Typ `App.AppHost.AppHostMarker`.

- [x] **Step 1:** CLI aktualisieren (nach Freigabe): `dotnet tool update --global Aspire.Cli --version 17.0.0`, dann `aspire --version`. Expected: `17.0.0+…`.
- [x] **Step 2: Failing Scenario.** `Specs.csproj` (`OutputType Exe`, Pakete `TUnit`, `Reqnroll.TUnit`, `Aspire.Hosting.Testing`, Referenz `src/AppHost`).

```gherkin
Feature: Lokale Orchestrierung

  Rule: Lokale Orchestrierung

    Scenario: Anwendung lokal starten
      Given .NET 11 SDK, Node.js und laufendes Docker
      When der AppHost gestartet wird
      Then sind folgende Dienste betriebsbereit
        | dienst   |
        | postgres |
        | mailpit  |
        | api      |
```
```csharp
using Aspire.Hosting;
using Aspire.Hosting.Testing;
using Reqnroll;

namespace App.Specs.Steps;

[Binding]
public sealed class OrchestrationSteps : IAsyncDisposable
{
    private readonly CancellationTokenSource _timeout = new(TimeSpan.FromMinutes(5));
    private DistributedApplication? _app;

    [Given(".NET 11 SDK, Node.js und laufendes Docker")]
    public void GivenToolchain() { } // fehlt etwas, schlägt der Start fehl

    [When("der AppHost gestartet wird")]
    public async Task WhenAppHostStarts()
    {
        var builder = await DistributedApplicationTestingBuilder
            .CreateAsync(typeof(App.AppHost.AppHostMarker), _timeout.Token);
        _app = await builder.BuildAsync(_timeout.Token);
        await _app.StartAsync(_timeout.Token);
    }

    [Then("sind folgende Dienste betriebsbereit")]
    public async Task ThenServicesAreHealthy(DataTable services)
    {
        foreach (var row in services.Rows)
        {
            var state = await _app!.ResourceNotifications
                .WaitForResourceHealthyAsync(row["dienst"], _timeout.Token);
            await Assert.That(state.Snapshot.State?.Text).IsEqualTo("Running");
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_app is not null) await _app.DisposeAsync();
        _timeout.Dispose();
    }
}
```

- [x] **Step 3:** Run `dotnet test --project Tests/Specs`. Expected: FAIL, `AppHostMarker` fehlt. Falls `CreateAsync(Type, CancellationToken)` nicht existiert, Signatur in der Aspire-17-API nachschlagen, bevor Code geändert wird.
- [x] **Step 4:** AppHost anlegen. `AppHost.csproj`: `Sdk="Microsoft.NET.Sdk"`, `OutputType Exe`, `UserSecretsId app-apphost`, Pakete `Aspire.Hosting.AppHost`, `.Dotnet`, `.PostgreSQL`, `.JavaScript`. `AppHostMarker.cs`: `namespace App.AppHost; public sealed class AppHostMarker;`

```csharp
var builder = DistributedApplication.CreateBuilder(args);

var postgres = builder.AddPostgres("postgres");
var database = postgres.AddDatabase("appdb");

var mailpit = builder.AddContainer("mailpit", "axllent/mailpit", "v1.34.0")
    .WithHttpEndpoint(targetPort: 8025, name: "ui")
    .WithEndpoint(targetPort: 1025, name: "smtp", scheme: "tcp")
    .WithHttpHealthCheck("/readyz", endpointName: "ui");

builder.AddDotnetProject("api", "../Api/Api.csproj")
    .WithReference(database).WaitFor(database)
    .WaitFor(mailpit)
    .WithEnvironment("Smtp__Endpoint", mailpit.GetEndpoint("smtp"))
    .WithHttpHealthCheck("/health", endpointName: "https");

builder.Build().Run();
```
Ein Daten-Volume folgt in Plan 2 zusammen mit den Migrationen, damit Tests mit leerer Datenbank starten.

- [x] **Step 5:** `launchSettings.json` mit Profil `https` erzeugen (Vorlage: `dotnet new aspire-apphost` in einem Wegwerfordner; Ports übernehmen). `dotnet test --project Tests/Specs`. Expected: 1 Scenario bestanden. Bei Fehlern zuerst die Ressourcen-Logs lesen.
- [x] **Step 6: Commit** `feat: orchestrate postgres, mailpit and api with aspire 17`

### Task 4: Angular-App mit Bootstrap 6 im AppHost

**Files:**
- Create: `src/web/` (Angular CLI), `src/web/proxy.conf.mjs`, `scripts/export-dev-cert.sh`, `README.md`
- Modify: `src/web/angular.json`, `src/web/src/styles.scss`, `src/AppHost/Program.cs`, `Tests/Specs/Features/LokaleOrchestrierung.feature`, `.gitignore`, `.claude/skills/devops-agent/SKILL.md`
- Test: `Tests/web/app.spec.ts`

**Interfaces:** Produces Ressource `web` auf `https://localhost:4200`; Pfad `/api` wird an die Ressource `api` weitergeleitet.

- [x] **Step 1: Failing Scenario:** in der Tabelle der Feature-Datei die Zeile `| web |` ergänzen. Run `dotnet test --project Tests/Specs`. Expected: FAIL (Ressource `web` unbekannt).
- [x] **Step 2:** App erzeugen:
```bash
npx @angular/cli@22.3 new web --directory src/web --style=scss --routing --ssr=false --skip-git --package-manager=npm
```
```bash
npm --prefix src/web install --save-exact bootstrap@6.0.0-alpha.2
```
```bash
npm --prefix src/web install @floating-ui/dom@^1.8.0
```
`src/web/src/styles.scss`: `@use "bootstrap/scss/bootstrap";`
- [x] **Step 3: Angular-Test** `Tests/web/app.spec.ts`:
```ts
import { TestBed } from '@angular/core/testing';
import { App } from '../../src/web/src/app/app';

describe('App', () => {
  it('stellt einen main-Bereich bereit', async () => {
    const fixture = TestBed.createComponent(App);
    await fixture.whenStable();
    expect(fixture.nativeElement.querySelector('main')).not.toBeNull();
  });
});
```
Die erzeugte Datei `src/web/src/app/app.spec.ts` entfernen und `Tests/web` in `angular.json` (`test`-Target, `include`) und `tsconfig.spec.json` aufnehmen. Run `npm --prefix src/web test -- --watch=false`. Expected: FAIL (kein `main`). Findet der Runner Tests außerhalb des Projektordners nicht, Ursache anhand der Builder-Doku klären; Tests nicht nach `src/` verschieben.
- [x] **Step 4:** `app.html` ersetzen durch
```html
<main class="container">
  <h1>App</h1>
  <router-outlet />
</main>
```
Test erneut: Expected PASS.
- [x] **Step 5:** Proxy und Zertifikat. `proxy.conf.mjs`:
```js
const target = process.env['services__api__https__0'];
if (!target) throw new Error('API-Adresse fehlt: Anwendung über den AppHost starten.');

export default { '/api': { target, secure: false, changeOrigin: false } };
```
`secure: false` betrifft nur die lokale Strecke Dev-Server → API. `scripts/export-dev-cert.sh` (ausführbar):
```bash
#!/bin/sh
set -eu
mkdir -p .certs
dotnet dev-certs https --export-path .certs/localhost.pem --format Pem --no-password
chmod 600 .certs/localhost.key
```
`.gitignore` um `.certs/` ergänzen. In `angular.json` unter `serve.options`: `"proxyConfig": "proxy.conf.mjs"`, `"host": "localhost"`, `"ssl": true`, `"sslCert": "../../.certs/localhost.pem"`, `"sslKey": "../../.certs/localhost.key"`.
- [x] **Step 6:** In `src/AppHost/Program.cs` den API-Ausdruck einer Variable `api` zuweisen und vor `builder.Build()` einfügen:
```csharp
builder.AddJavaScriptApp("web", "../web", "start")
    .WithReference(api).WaitFor(api)
    .WithHttpsEndpoint(port: 4200, env: "PORT", isProxied: false)
    .WithHttpHealthCheck("/", endpointName: "https");
```
Script `start` in `package.json`: `ng serve --port ${PORT:-4200}`.
- [x] **Step 7:** `scripts/export-dev-cert.sh`, dann `dotnet test`. Expected: alle Tests bestanden, 4 Dienste betriebsbereit.
- [x] **Step 8: Manuelle Prüfung:** `aspire run`; Dashboard zeigt vier gesunde Ressourcen; `https://localhost:4200` zeigt „App“ ohne Zertifikatswarnung; `https://localhost:4200/api/anything` liefert 401.
- [x] **Step 9:** `README.md` mit Voraussetzungen (.NET 11 SDK, Node ≥ 22.22.3/24.15/26, Docker, Aspire CLI 17), `scripts/export-dev-cert.sh`, `aspire run`, `dotnet test`. Im Skill `devops-agent` unter „Aspire 17“ ergänzen: „C#-AppHosts brauchen zwingend das Aspire-CLI-Bundle passender Version (`ASPIRE013`).“
- [x] **Step 10:** Spec-Tasks 1 und 2 abhaken, Status auf `in-progress`. **Commit** `feat(web): add angular 22 app with bootstrap 6 to apphost`

---

## Abweichungen bei der Ausführung (2026-11-25)
- **npm-Workspace:** `package.json` im Root mit `workspaces: ["src/web"]`. Ohne ihn lösen Tests in `Tests/web` die Angular-Pakete nicht auf.
- **Test-`include`:** `../../../Tests/web/**/*.spec.ts`, weil relativ zu `src/web/src` aufgelöst wird.
- **Sass:** `@use "bootstrap/scss/bootstrap.scss";` mit Dateiendung.
- **Angular-Test:** prüft `main h1` = `App`; der geplante Test wäre schon mit der Standardvorlage grün gewesen.
- **launchSettings:** von Hand angelegt statt aus einer Vorlage; zusätzlich für die API.
- **Offen:** Das Production-Budget (500 kB) wird durch das vollständige Bootstrap-CSS überschritten (rund 602 kB, Warnung).
