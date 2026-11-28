# Zuverlässige Zustellung – Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Nachrichten überstehen Neustarts und Mailausfälle, enthalten gespeichert keine Geheimnisse, und der Betrieb erfährt per Befehl, was gescheitert ist.

**Architecture:** Application beschreibt nur die Absicht einer Nachricht und erzeugt Links beim Versand; sie kennt Wolverine nicht. Api richtet die dauerhafte Warteschlange, die Fehlerregeln und die Befehle ein. Infrastructure speichert gescheiterte Registrierungen und ordnet Fehler des Mailversands ein.

**Tech Stack:** .NET 11, Wolverine 6.65.1 mit `WolverineFx.PostgreSQL` 6.65.1, EF Core 11, PostgreSQL 18.6, TUnit, Docker Compose.

**Spec:** `UserStories/archive/2026-11-28-delivery-reliability.openspec.md` (Annahmen mit der Zustimmung zum Plan bestätigt).

## Beim Planen erprobt (2026-11-27, Wegwerf-Programm und Wegwerf-Datenbank ohne Volume)
| Frage | Ergebnis |
|---|---|
| **Gescheiterte nicht dauerhafte Nachricht** | **Wird trotzdem in `wolverine_dead_letters` gespeichert**; eine Registrierung enthielt das Passwort (binär, eine Textsuche übersieht es) |
| Schutz 1: `chain.OnAnyException().Discard()` | nichts gespeichert (auch beim Veröffentlichen aus einem Handler); `.And(...)` kann den Fehler vermerken |
| Schutz 2: `[JsonIgnore]` am Passwort | Eintrag ohne Passwort; der Handler sieht es weiterhin |
| `InvokeAsync`, der scheitert | nicht gespeichert; mit Verwerfen-Regel auf allen anderen Ketten wirft er weiterhin |
| Während Verarbeitung, Herunterfahren, Abbruch (nicht dauerhaft) | nichts gespeichert |
| Schema `delivery` ohne `CREATE` auf der Datenbank | scheitert (42501); gelingt nur mit vorab angelegtem Schema |
| Schema `public` | gelingt mit den Rechten aus Etappe 2; zweiter Lauf ohne Wirkung; fremde Tabelle unverändert |
| Anlegen ohne Start | `IMessageStore.Admin.MigrateAsync()` auf einem nicht gestarteten Host |
| Laufzeitrechte | `SELECT, INSERT, UPDATE, DELETE` und Sequenzen genügen; keine Fehler im Datenbanklog; Ändern und Löschen der Tabellen wird abgelehnt |
| Ohne Rechte oder ohne Datenbank | Start scheitert |
| `DisableAllWolverineMessagePersistence()` | Start ohne Datenbank gelingt, Zustellung im Speicher |
| Wartende Wiederholung, harter Abbruch | läuft weiter; Versuchszähler und `SentAt` bleiben |
| Abbruch mitten im Versand | erneuter Versuch (mindestens einmal) |
| `ReplayAsync` | Versuche zählen neu, **`SentAt` bleibt** |
| `EditAndReplayAsync(id, JSON)` | neue Nachricht mit neuem Annahmezeitpunkt; JSON mit `JsonSerializerOptions.Web` |
| Befehle ohne Start | `AllIncomingAsync`, `QueryAsync`, `EditAndReplayAsync`, `DiscardAsync` gehen mit dem API-Konto |
| `DeadLetterEnvelopeQuery` | `PageSize` ist standardmäßig **100**; `QueryAsync` liefert `Message == null`, der Inhalt steht in `Envelope.Data` |
| Löschen | Standard: zugestellt nach 5 min (Bereinigung jede Minute), gescheitert 10 Tage; abgelaufene Einträge werden gelöscht |
| Fehlertexte | `exception_message` ist die Meldung der Ausnahme und enthielt im Versuch die Adresse |

**Nicht erprobt:** Zusammenspiel mit `UserManager`, Wolverine-Codeerzeugung im Projekt, `PreviewSubscriptions` im Strukturtest, Mailpit mit `MP_SMTP_ALLOWED_RECIPIENTS`, ob `PublishAsync` aus einem Handler vor dessen Ende speichert, `Replayable = false` als Filter, `runtime.Services`. Der Plancode ist nicht gebaut.

## Downloads
Beim Planen aus nuget.org geladen (genehmigt): `WolverineFx.PostgreSQL`/`RDBMS` 6.65.1, `Weasel.Core`/`Postgresql` 9.50.0, `JasperFx`/`.Events` 2.101.0, `Npgsql` 8.0.6 und 9.0.4, `Npgsql.NetTopologySuite` 9.0.4, `NetTopologySuite` 2.0.0 und 2.5.0, `NetTopologySuite.IO.PostGis` 2.1.0, `Patched.DistributedLock.Core` 1.0.11, `Patched.DistributedLock.Postgres` 1.3.3 (zusammen rund 11,5 MB). Im Projekt gilt weiterhin `Npgsql` 11.0.0.
Bei der Ausführung ist erlaubt: dieselben Pakete in denselben Versionen erneut laden, auch beim Bauen des Images (`dotnet publish` im Container), und bereits genehmigte Images mit demselben Digest. **Jedes andere neue Paket oder Image: anhalten und fragen.**

## Global Constraints
- Branch `feature/account-authentication`; **nicht pushen, nicht mergen, nichts deployen.** Conventional Commits mit `Co-Authored-By: Claude Sonnet 5.5 <noreply@anthropic.com>`. Commit nur nach grünem Lauf (`&&`).
- Test vor Implementierung, jeden neuen Test zuerst rot sehen. Alle Tests in `Tests/`.
- **Keine Passwörter, Codes, Tokens oder Links** in gespeicherten Daten, Logs, Ausgaben oder im Repository.
- Nur `AccountMail` ist dauerhaft. Jede andere Nachricht wird nach einem Fehler verworfen.
- Die Verschlüsselungs- und Widerrufsprüfung des Mailversands wird nirgends abgeschaltet. Keine neuen Datenbankrechte, Linux Capabilities oder Dienste als Root.
- **Haltepunkte (anhalten und fragen):** Wolverine kann eine Anforderung nicht erfüllen; die Zeitmessung verfehlt ihr Kriterium; ein neues Recht wäre nötig.
- Keine Einstellung, mit der sich Persistenz, Fristen oder Schutzregeln im Betrieb abschalten oder ändern lassen.
- `app-postgres-data` enthält ein echtes lokales Konto: **nicht anfassen**. Betriebstests nur in Projekten `app-prod-test*`. Kein `docker system prune`, kein `docker volume prune`.
- Gegenproben-Dateien mit `cp` ohne `-p` wiederherstellen und `touch`, sonst übersetzt MSBuild nicht neu.
- Vor Testläufen `aspire stop --non-interactive`.
- `SpecCoverageTests` ist seit der neuen Spec rot und wird erst in Task 7 grün; bis dahin kein Commit.

## Dateien
| Datei | Aufgabe |
|---|---|
| `src/Application/Features/Mail/{AccountMail,AccountMailHandler,MailTexts,DeferredMail}.cs` | Absicht statt Link, Versandregeln, Aufschieben |
| `src/Application/Abstractions/DeliveryFailures.cs` (neu), `TransientMailException.cs` (entfällt) | Fehlerarten |
| `src/Application/Features/Delivery/DeliveryReport.cs` (neu) | Bewertung für den Prüfbefehl |
| `src/Application/Features/{Registration,Recovery,Administration,Session}/…` | ohne `PublicUrl`, `DeferAsync`, `[JsonIgnore]` |
| `src/Infrastructure/Mail/{SmtpMailSender,MailFailures}.cs` | Ablehnung erkennen, nach dem Senden nie scheitern |
| `src/Infrastructure/Delivery/{FailedRegistration,RegistrationFailures}.cs` (neu), `AppDbContext`, Migration | gescheiterte Registrierungen |
| `src/Api/Delivery/{DeliverySetup,DeliveryPolicy}.cs` (neu), `Program.cs`, `WolverineMailOutbox.cs` | Warteschlange und Regeln |
| `src/Api/Operations/{Commands,DeliveryCommands}.cs` | Schemaschritt und Befehle |
| `Tests/Deployment/{DeliveryTests.cs,Stack.cs,Mailpit.cs,compose.test.yaml}` | Betriebstests |

---

### Task 1: Nachrichten ohne Links, Fehlerarten

**Interfaces – Produces:** `record AccountMail(AccountMailKind Kind, string To, string LanguageCode, string? AccountId = null, SignInFactors? Factors = null, DateTimeOffset AcceptedAt = default)`; `MailTexts.Render(AccountMail mail, string? link = null)`; `AccountMailHandler.Window` (24 h); `MailRejectedException(int status, Exception inner)`, `DeliveryFailedException(string reason, Exception inner)`, `DeliveryDeferredException(Exception inner)`; `bool MailFailures.IsRejection(Exception)`; `ConfirmationMail.QueueAsync(AccountRef account, IMailOutbox outbox)`.

- [ ] **Step 1: Rote Tests.** `Tests/Application.Tests/AccountMailHandlerTests.cs`:

```csharp
using App.Application.Abstractions;
using App.Application.Features.Mail;

namespace App.Application.Tests;

public class AccountMailHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 27, 12, 0, 0, TimeSpan.Zero);
    private static readonly PublicUrl Url = new(new Uri("https://app.test"));
    private readonly FakeAccounts _accounts = new();
    private readonly StubSender _sender = new();

    private sealed class FixedTime(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private sealed class StubSender : IMailSender
    {
        public Exception? Failure { get; set; }
        public List<string> Bodies { get; } = [];

        public Task SendAsync(string to, string subject, string body, CancellationToken ct)
        {
            if (Failure is not null) throw Failure;
            Bodies.Add(body);
            return Task.CompletedTask;
        }
    }

    private Task Send(AccountMailKind kind, string? accountId = "a@example.test", TimeSpan? age = null,
        CancellationToken ct = default) =>
        AccountMailHandler.Handle(new(kind, "a@example.test", "de", accountId, AcceptedAt: Now - (age ?? TimeSpan.Zero)),
            _sender, _accounts, _accounts, Url, new FixedTime(Now), ct);

    [Test]
    [Arguments(AccountMailKind.Confirmation, false, "/confirm-email?accountId=a%40example.test&token=tok")]
    [Arguments(AccountMailKind.PasswordReset, true, "/reset-password?accountId=a%40example.test&token=reset-tok")]
    public async Task Link_IsCreatedWhenSending(AccountMailKind kind, bool confirmed, string expected)
    {
        _accounts.Add("a@example.test", "ein-langes-passwort", confirmed);

        await Send(kind);

        await Assert.That(_sender.Bodies.Single()).Contains("https://app.test" + expected);
    }

    [Test]
    [Arguments(AccountMailKind.Confirmation, "a@example.test", true)]
    [Arguments(AccountMailKind.Confirmation, "weg@example.test", false)]
    [Arguments(AccountMailKind.PasswordReset, "weg@example.test", false)]
    [Arguments(AccountMailKind.PasswordReset, null, false)]
    public async Task ObsoleteLinkMail_IsDroppedSilently(AccountMailKind kind, string? accountId, bool confirmed)
    {
        _accounts.Add("a@example.test", "ein-langes-passwort", confirmed);

        await Send(kind, accountId);

        await Assert.That(_sender.Bodies).IsEmpty();
    }

    [Test]
    public async Task OtherMail_NeedsNoAccount()
    {
        await Send(AccountMailKind.PasswordChanged, accountId: null);

        await Assert.That(_sender.Bodies).HasSingleItem();
    }

    [Test]
    public async Task Failure_WithinTheWindow_IsDeferred()
    {
        _sender.Failure = new TimeoutException("geheim");

        var error = await Assert.ThrowsAsync<DeliveryDeferredException>(
            () => Send(AccountMailKind.PasswordChanged, age: TimeSpan.FromHours(23.9)));

        await Assert.That(error!.Message).DoesNotContain("geheim");
    }

    [Test]
    public async Task AfterTheWindow_DeliveryFails()
    {
        _sender.Failure = new TimeoutException("geheim");

        var error = await Assert.ThrowsAsync<DeliveryFailedException>(
            () => Send(AccountMailKind.PasswordChanged, age: TimeSpan.FromHours(24)));

        await Assert.That(error!.Message).Contains("TimeoutException").And.DoesNotContain("geheim");
    }

    // Der gespeicherte Fehlertext stammt von der Anwendung, nie vom Mailserver.
    [Test]
    public async Task Rejection_FailsAtOnce_WithoutServerText()
    {
        _sender.Failure = new MailRejectedException(550, new InvalidOperationException("550 geheim a@example.test"));

        var error = await Assert.ThrowsAsync<DeliveryFailedException>(() => Send(AccountMailKind.PasswordChanged));

        await Assert.That(error!.Message).Contains("550").And.DoesNotContain("geheim").And.DoesNotContain("@");
    }

    [Test]
    public async Task Cancellation_ByTheHost_StaysACancellation()
    {
        using var stopping = new CancellationTokenSource();
        await stopping.CancelAsync();
        _sender.Failure = new OperationCanceledException(stopping.Token);

        await Assert.ThrowsAsync<OperationCanceledException>(
            () => Send(AccountMailKind.PasswordChanged, ct: stopping.Token));
    }
}
```
Bestehende Linkprüfungen anpassen: `RecoveryTests.Request_SendsLink_ForConfirmedAccount` → `await Assert.That(mail.AccountId).IsEqualTo("a@example.test");`; `RegistrationTests.NewAddress_…` und `AdministrationTests.ResendingConfirmation_SendsALink` entsprechend auf `Kind` und `AccountId` prüfen. Handler-Aufrufe in den Tests ohne `PublicUrl`.

`MailFailureTests`: Die Listen `Transient`/`Permanent` und ihre zwei Tests ersetzen:

```csharp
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
```
`SilentMailServer_…` und `UnreachableMailServer_…` erwarten `TimeoutException` bzw. `SocketException` (umbenennen in `…_FailsTheAttempt`); `SenderTo` bekommt `NullLogger<SmtpMailSender>.Instance`.

- [ ] **Step 2:** `dotnet test --project Tests/Application.Tests` und `Tests/Infrastructure.Tests` → rot.
- [ ] **Step 3: Implementierung.** `Abstractions/DeliveryFailures.cs` (`TransientMailException.cs` löschen):

```csharp
namespace App.Application.Abstractions;

/// <summary>Der Mailserver lehnt die Nachricht oder ihren Empfänger endgültig ab.</summary>
public sealed class MailRejectedException(int status, Exception inner)
    : Exception($"Mailserver lehnt ab ({status}).", inner);

// Die Meldungen der beiden folgenden Ausnahmen werden gespeichert. Sie enthalten nie Texte von außen.

/// <summary>Zustellung endgültig gescheitert.</summary>
public sealed class DeliveryFailedException(string reason, Exception inner)
    : Exception($"Zustellung gescheitert: {reason}.", inner);

/// <summary>Zustellung gerade gescheitert; ein späterer Versuch folgt.</summary>
public sealed class DeliveryDeferredException(Exception inner)
    : Exception($"Zustellung verschoben: {inner.GetType().Name}.", inner);
```
`AccountMail.cs`:

```csharp
/// <summary>
/// Die Absicht einer Nachricht. Wird gespeichert: nie Passwörter, Codes, Tokens oder Links aufnehmen.
/// </summary>
public record AccountMail(AccountMailKind Kind, string To, string LanguageCode, string? AccountId = null,
    SignInFactors? Factors = null, DateTimeOffset AcceptedAt = default)
{
    public override string ToString() => nameof(AccountMail); // keine Inhalte in Logs
}
```
`AccountMailHandler.cs`:

```csharp
using App.Application.Abstractions;

namespace App.Application.Features.Mail;

public static class AccountMailHandler
{
    /// <summary>So lange ab der Annahme wird zugestellt.</summary>
    public static readonly TimeSpan Window = TimeSpan.FromHours(24);

    public static async Task Handle(AccountMail mail, IMailSender sender, IAccountDirectory accounts,
        ICredentialService credentials, PublicUrl url, TimeProvider time, CancellationToken ct)
    {
        try
        {
            string? link = null;
            if (mail.Kind is AccountMailKind.Confirmation or AccountMailKind.PasswordReset)
            {
                // Erst jetzt: So liegt nie ein Token gespeichert, und seine Gültigkeit beginnt mit dem Versand.
                link = await LinkAsync(mail, accounts, credentials, url);
                if (link is null) return; // Der Anlass ist entfallen.
            }
            var (subject, body) = MailTexts.Render(mail, link);
            await sender.SendAsync(mail.To, subject, body, ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (MailRejectedException e) { throw new DeliveryFailedException(e.Message.TrimEnd('.'), e); }
        catch (Exception e)
        {
            if (time.GetUtcNow() - mail.AcceptedAt >= Window)
                throw new DeliveryFailedException($"Frist abgelaufen ({e.GetType().Name})", e);
            throw new DeliveryDeferredException(e);
        }
    }

    private static async Task<string?> LinkAsync(
        AccountMail mail, IAccountDirectory accounts, ICredentialService credentials, PublicUrl url)
    {
        if (mail.AccountId is null || await accounts.FindByIdAsync(mail.AccountId) is not { } account) return null;
        string path, token;
        if (mail.Kind == AccountMailKind.Confirmation)
        {
            if (account.Confirmed) return null;
            (path, token) = ("/confirm-email", await accounts.CreateConfirmationTokenAsync(account));
        }
        else (path, token) = ("/reset-password", await credentials.CreatePasswordResetTokenAsync(account));
        return new Uri(url.Value,
            $"{path}?accountId={Uri.EscapeDataString(account.Id)}&token={Uri.EscapeDataString(token)}").AbsoluteUri;
    }
}
```
`MailTexts.Render(AccountMail mail, string? link = null)`: in den vier Texten `{mail.Link}` durch `{link}` ersetzen.
`ConfirmationMail`:

```csharp
public static class ConfirmationMail
{
    public static Task QueueAsync(AccountRef account, IMailOutbox outbox) =>
        outbox.QueueAsync(new(AccountMailKind.Confirmation, account.Email, account.Language.Code, account.Id));
}
```
`ResendConfirmationHandler`, `CompleteRegistrationHandler`, `ChangeAccountHandler`: Aufruf anpassen, Parameter `PublicUrl url` (und nicht mehr gebrauchte `accounts`) entfernen. `RequestPasswordResetHandler`: Token und Link entfallen; `await outbox.QueueAsync(new(AccountMailKind.PasswordReset, account.Email, account.Language.Code, account.Id));`, Parameter `credentials` und `url` entfernen.

`MailFailures.cs`:

```csharp
public static class MailFailures
{
    /// <summary>Nur die Ablehnung der Nachricht oder ihres Empfängers (5xx) ist endgültig.</summary>
    public static bool IsRejection(Exception e) => e is SmtpCommandException
    {
        ErrorCode: SmtpErrorCode.RecipientNotAccepted or SmtpErrorCode.MessageNotAccepted
    } command && (int)command.StatusCode >= 500;
}
```
`SmtpMailSender`: Konstruktor zusätzlich `ILogger<SmtpMailSender> logger`; die drei `catch` ersetzen:

```csharp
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
```
`Program.cs` vorläufig: `OnException<TransientMailException>` durch `OnException<DeliveryDeferredException>` ersetzen.
- [ ] **Step 4:** beide Projekte und `Tests/Api.Tests` grün; `dotnet build App.slnx`.

### Task 2: Sperrnachricht erst nach der Anfrage speichern

**Interfaces – Produces:** `Task IMailOutbox.DeferAsync(AccountMail mail)`; `record DeferredMail(AccountMail Mail)` mit `DeferredMailHandler`.

- [ ] **Step 1: Roter Test** `Tests/Application.Tests/LockoutMailTests.cs`. `RecordingOutbox` (Fakes.cs) und die gleichnamige Klasse in `Tests/Specs/Steps/ParallelSignInSteps.cs` bekommen `public Task DeferAsync(AccountMail mail) => QueueAsync(mail);`.

```csharp
using App.Application.Abstractions;
using App.Application.Features.Mail;
using App.Application.Features.Session;
using App.Domain.Accounts;

namespace App.Application.Tests;

public class LockoutMailTests
{
    /// <summary>Speichern dauert ewig; Vormerken ist sofort fertig.</summary>
    private sealed class SlowStorage : IMailOutbox
    {
        private readonly TaskCompletionSource _never = new();
        public List<AccountMail> Deferred { get; } = [];
        public Task QueueAsync(AccountMail mail) => _never.Task;

        public Task DeferAsync(AccountMail mail)
        {
            Deferred.Add(mail);
            return Task.CompletedTask;
        }
    }

    // Nur ein vorhandenes Konto löst die Nachricht aus. Wartete die Anfrage auf das Speichern, verriete ihre Dauer es.
    [Test]
    public async Task SlowStorage_DoesNotDelayTheLockingSignIn()
    {
        var accounts = new FakeAccounts();
        accounts.Add("a@example.test", "ein-langes-passwort", confirmed: true);
        var outbox = new SlowStorage();
        var account = (await accounts.FindByIdAsync("a@example.test"))!;
        Task<(bool, bool)> Fail() => CredentialGate.TryAsync(account, () => Task.FromResult(false),
            resetFailuresOnSuccess: false, accounts, outbox, Slots.None);
        for (var i = 0; i < 4; i++) await Fail();

        var locking = Fail();
        var finished = await Task.WhenAny(locking, Task.Delay(TimeSpan.FromSeconds(2)));

        await Assert.That(finished).IsSameReferenceAs((Task)locking);
        await Assert.That(outbox.Deferred.Single().Kind).IsEqualTo(AccountMailKind.LockedOut);
    }

    [Test]
    public async Task DeferredMail_IsQueuedAfterwards()
    {
        var outbox = new RecordingOutbox();
        var mail = new AccountMail(AccountMailKind.LockedOut, "a@example.test", "de");

        await DeferredMailHandler.Handle(new(mail), outbox);

        await Assert.That(outbox.Sent.Single()).IsEqualTo(mail);
    }
}
```
- [ ] **Step 2:** rot sehen.
- [ ] **Step 3:** `IMailOutbox`:

```csharp
/// <summary>
/// Wie QueueAsync, aber erst nach der laufenden Anfrage gespeichert. Für Wege, deren Dauer nicht verraten darf,
/// ob es ein Konto gibt.
/// </summary>
Task DeferAsync(AccountMail mail);
```
`Features/Mail/DeferredMail.cs`:

```csharp
using App.Application.Abstractions;

namespace App.Application.Features.Mail;

public record DeferredMail(AccountMail Mail)
{
    public override string ToString() => nameof(DeferredMail); // keine Inhalte in Logs
}

public static class DeferredMailHandler
{
    public static Task Handle(DeferredMail deferred, IMailOutbox outbox) => outbox.QueueAsync(deferred.Mail);
}
```
`CredentialGate`: `outbox.QueueAsync` → `outbox.DeferAsync`.
`WolverineMailOutbox`:

```csharp
using App.Application.Abstractions;
using App.Application.Features.Mail;
using Wolverine;

namespace App.Api;

public sealed class WolverineMailOutbox(IMessageBus bus, TimeProvider time, ILogger<WolverineMailOutbox> logger)
    : IMailOutbox
{
    public async Task QueueAsync(AccountMail mail)
    {
        var accepted = mail.AcceptedAt == default ? mail with { AcceptedAt = time.GetUtcNow() } : mail;
        try { await bus.PublishAsync(accepted); }
        // Die zugehörige Änderung ist bereits wirksam; die Anfrage darf deshalb nicht scheitern.
        catch (Exception e) { logger.LogError(e, "Nachricht konnte nicht gespeichert werden ({Kind}).", mail.Kind); }
    }

    // Nur im Arbeitsspeicher; gespeichert wird nach der Anfrage.
    public Task DeferAsync(AccountMail mail) =>
        bus.PublishAsync(new DeferredMail(mail with { AcceptedAt = time.GetUtcNow() })).AsTask();
}
```
**Ohne eigenen Test:** der `catch` in `QueueAsync` (ein Ersatz für `IMessageBus` wäre unverhältnismäßig groß). In Task 6 prüfen und als Ergebnis festhalten, ob `PublishAsync` aus einem Handler sofort oder erst nach dessen Ende speichert. Speichert es erst danach, greift der `catch` dort nicht; dann **anhalten**, weil die Anfrage trotz wirksamer Änderung scheitern könnte.
- [ ] **Step 4:** `Tests/Application.Tests` grün, `dotnet build App.slnx`. **Gegenprobe:** in `CredentialGate` zurück auf `QueueAsync` → `SlowStorage_…` rot; wiederherstellen.

### Task 3: Dauerhafte Warteschlange und Schutzregeln

**Interfaces – Produces:** `DeliverySetup.UseDeliveryRules(this WolverineOptions)`, `DeliverySetup.UseStorage(this WolverineOptions, string connectionString, bool createStorage)`, `IHost DeliverySetup.StorageHost(string connectionString)`, `DeliverySetup.Retention` (7 Tage).

- [ ] **Step 1: Paket.** `Directory.Packages.props`: `<PackageVersion Include="WolverineFx.PostgreSQL" Version="6.65.1" />`; `Api.csproj`: `<PackageReference Include="WolverineFx.PostgreSQL" />`. `dotnet list src/Api/Api.csproj package --include-transitive` muss `Npgsql 11.0.0` zeigen; `--vulnerable --include-transitive` ohne Fund.
- [ ] **Step 2: Rote Tests.** `Tests/Application.Tests/RegistrationSecrecyTests.cs`:

```csharp
using System.Text.Json;
using App.Application.Features.Registration;
using App.Domain.Accounts;

namespace App.Application.Tests;

public class RegistrationSecrecyTests
{
    // Zweite Schutzschicht: Selbst wenn eine Registrierung gespeichert würde, fehlte das Passwort.
    [Test]
    public async Task SerializedRegistration_HasNoPassword()
    {
        EmailAddress.TryCreate("a@example.test", out var email);
        var registration = new CompleteRegistration(email, "streng-geheim-7f3a", Language.German, Theme.System,
            ColorTheme.Aurora);

        var json = JsonSerializer.Serialize(registration, JsonSerializerOptions.Web);

        await Assert.That(json).DoesNotContain("streng-geheim-7f3a").And.DoesNotContain("password", StringComparison.OrdinalIgnoreCase);
        await Assert.That(registration.Password).IsEqualTo("streng-geheim-7f3a");
    }
}
```
`Tests/Api.Tests/DeliverySetupTests.cs`:

```csharp
using App.Api.Delivery;
using App.Application.Features.Mail;
using JasperFx;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using System.Runtime.CompilerServices;
using Wolverine;
using Wolverine.Configuration;
using Wolverine.Runtime;

namespace App.Api.Tests;

public class DeliverySetupTests
{
    [Test]
    public async Task Storage_UsesTheSpecifiedPeriods()
    {
        var options = new WolverineOptions();

        options.UseStorage("Host=db;Username=a;Password=b", createStorage: false);

        var durability = options.Durability;
        await Assert.That(options.AutoBuildMessageStorageOnStartup).IsEqualTo(AutoCreate.None);
        await Assert.That(durability.Mode).IsEqualTo(DurabilityMode.Solo);
        await Assert.That(durability.DeadLetterQueueExpirationEnabled).IsTrue();
        await Assert.That(durability.DeadLetterQueueExpiration).IsEqualTo(TimeSpan.FromDays(7));
        // Zugestelltes ist spätestens nach einer Stunde gelöscht.
        await Assert.That(durability.KeepAfterMessageHandling + durability.HandledMessageCleanupPollingTime)
            .IsLessThan(TimeSpan.FromHours(1));
    }

    // Jede Nachrichtenart: Nur die Mail darf auf einem dauerhaften Weg liegen.
    [Test]
    public async Task OnlyAccountMail_IsDurable()
    {
        await using var factory = new WebApplicationFactory<Program>();
        using var client = factory.CreateClient();
        var runtime = factory.Services.GetRequiredService<IWolverineRuntime>();
        using var scope = factory.Services.CreateScope();
        var bus = scope.ServiceProvider.GetRequiredService<IMessageBus>();
        var durable = new List<string>();
        var types = typeof(AccountMail).Assembly.GetTypes()
            .Where(t => t.Name.EndsWith("Handler", StringComparison.Ordinal))
            .SelectMany(t => t.GetMethods().Where(m => m.Name == "Handle" && m.IsStatic))
            .Select(m => m.GetParameters()[0].ParameterType).Distinct().ToList();

        foreach (var type in types)
            foreach (var envelope in bus.PreviewSubscriptions(RuntimeHelpers.GetUninitializedObject(type)))
                if (runtime.Endpoints.EndpointFor(envelope.Destination!)!.Mode == EndpointMode.Durable)
                    durable.Add(type.Name);

        await Assert.That(types.Count).IsGreaterThan(25);
        await Assert.That(string.Join(",", durable.Distinct())).IsEqualTo(nameof(AccountMail));
    }
}
```
`PreviewSubscriptions` ist nicht erprobt. Liefert es etwas anderes, einen gleichwertigen Weg über die Laufzeit suchen; die Aussage des Tests (alle Nachrichtenarten, nur `AccountMail` dauerhaft) bleibt.
In `ProductionDefaults.UseProductionSettings` ergänzen: `builder.ConfigureTestServices(services => services.DisableAllWolverineMessagePersistence());` (Usings `Microsoft.AspNetCore.TestHost`, `Wolverine`). Andere Factories mit `ConnectionStrings:appdb` genauso.
- [ ] **Step 3:** rot sehen.
- [ ] **Step 4: `Api/Delivery/DeliverySetup.cs`**

```csharp
using App.Application.Features.Mail;
using JasperFx;
using JasperFx.Core;
using Wolverine;
using Wolverine.Persistence.Durability;
using Wolverine.Postgresql;

namespace App.Api.Delivery;

/// <summary>Dauerhafte Zustellung. Nur die Mail wird gespeichert.</summary>
public static class DeliverySetup
{
    /// <summary>So lange bleibt Gescheitertes sichtbar.</summary>
    public static readonly TimeSpan Retention = TimeSpan.FromDays(7);

    // Der letzte Abstand wiederholt sich, bis die Anwendung nach 24 Stunden aufgibt.
    private static readonly TimeSpan[] RetryDelays =
        [10.Seconds(), 1.Minutes(), 5.Minutes(), 15.Minutes(), 30.Minutes(), 1.Hours()];

    public static void UseDeliveryRules(this WolverineOptions options)
    {
        options.LocalQueueFor<AccountMail>().UseDurableInbox();
        options.Policies.Add(new DeliveryPolicy(RetryDelays));
    }

    /// <remarks>Schema "public": Es gehört dem Konto des Schemaschritts; die Rechte aus Etappe 2 genügen.</remarks>
    public static void UseStorage(this WolverineOptions options, string connectionString, bool createStorage)
    {
        options.PersistMessagesWithPostgresql(connectionString, "public");
        options.AutoBuildMessageStorageOnStartup = createStorage ? AutoCreate.CreateOrUpdate : AutoCreate.None;
        // Eine Instanz: Offene Nachrichten werden nach einem Abbruch sofort wieder übernommen.
        options.Durability.Mode = DurabilityMode.Solo;
        options.Durability.DeadLetterQueueExpirationEnabled = true;
        options.Durability.DeadLetterQueueExpiration = Retention;
    }

    /// <summary>Nur für den Speicher, etwa in Befehlen. Wird nie gestartet.</summary>
    public static IHost StorageHost(string connectionString)
    {
        var builder = Host.CreateApplicationBuilder();
        builder.Logging.ClearProviders(); // Meldungen des Treibers können Verbindungsdaten enthalten.
        builder.UseWolverine(options =>
        {
            options.Discovery.DisableConventionalDiscovery();
            options.UseStorage(connectionString, createStorage: false);
        });
        return builder.Build();
    }
}
```
`Api/Delivery/DeliveryPolicy.cs`:

```csharp
using App.Application.Abstractions;
using App.Application.Features.Mail;
using JasperFx;
using JasperFx.CodeGeneration;
using Wolverine.Configuration;
using Wolverine.ErrorHandling;
using Wolverine.Runtime.Handlers;

namespace App.Api.Delivery;

/// <summary>
/// Wolverine speichert gescheiterte Nachrichten, auch nicht dauerhafte, mit ihrem Inhalt. Deshalb wird alles außer
/// der Mail nach einem Fehler verworfen; das gilt auch für künftige Nachrichten. Direkte Aufrufe werfen weiterhin.
/// </summary>
public sealed class DeliveryPolicy(TimeSpan[] retryDelays) : IHandlerPolicy
{
    public void Apply(IReadOnlyList<HandlerChain> chains, GenerationRules rules, IServiceContainer container)
    {
        foreach (var chain in chains)
        {
            if (chain.MessageType != typeof(AccountMail))
            {
                chain.OnAnyException().Discard();
                continue;
            }
            // Reihenfolge: Die erste passende Regel gilt.
            chain.OnException<DeliveryFailedException>().MoveToErrorQueue();
            chain.OnAnyException().ScheduleRetryIndefinitely(retryDelays);
        }
    }
}
```
`Program.cs`: in `UseWolverine` die bisherige Zustellregel samt Kommentar durch `options.UseDeliveryRules();` ersetzen und danach

```csharp
// Ohne Connection String (API-Tests) bleibt die Zustellung im Arbeitsspeicher.
if (builder.Configuration.GetConnectionString("appdb") is { Length: > 0 } storage)
    options.UseStorage(storage, createStorage: builder.Environment.IsDevelopment());
```
`CompleteRegistration`: `[property: System.Text.Json.Serialization.JsonIgnore] string Password`, Kommentar „Wird nie gespeichert; das Passwort ist zusätzlich von jeder gespeicherten Form ausgeschlossen.“; Kommentar in `WolverineRegistrationQueue` anpassen.
`Commands.MigrateAsync` nach `Database.MigrateAsync()` und vor den Rechten:

```csharp
// Nach den Migrationen, vor den Rechten: So erfassen sie auch die Tabellen der Zustellung.
using (var storage = DeliverySetup.StorageHost(configuration.GetConnectionString("appdb")!))
    await storage.Services.GetRequiredService<IMessageStore>().Admin.MigrateAsync();
```
- [ ] **Step 5:** `dotnet test --solution App.slnx` grün bis auf `SpecCoverageTests`; `dotnet test --project Tests/Deployment` grün (belegt Codeerzeugung, Speicher, Rechte und Versand im Betrieb). **Gegenproben:** (a) `[JsonIgnore]` entfernen → `SerializedRegistration_…` rot; (b) `UseDurableInbox()` entfernen → `OnlyAccountMail_IsDurable` rot.

### Task 4: Gescheiterte Registrierungen festhalten

**Interfaces – Produces:** `class FailedRegistration { long Id; DateTimeOffset At; string Error; }`, `AppDbContext.FailedRegistrations`; `RegistrationFailures` mit `void Add(Exception)`, `int Pending`, `Task FlushAsync(CancellationToken)`.

- [ ] **Step 1: Rote Tests** `Tests/Infrastructure.Tests/RegistrationFailuresTests.cs`:

```csharp
using App.Infrastructure.Delivery;
using App.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace App.Infrastructure.Tests;

public class RegistrationFailuresTests
{
    private static RegistrationFailures Create(out ServiceProvider provider)
    {
        var services = new ServiceCollection().AddLogging();
        services.AddDbContext<AppDbContext>(o => o.UseNpgsql("Host=127.0.0.1;Port=1;Database=x;Username=x;Timeout=1"));
        services.AddAccountIdentity();
        provider = services.BuildServiceProvider();
        return new(provider.GetRequiredService<IServiceScopeFactory>(), TimeProvider.System,
            NullLogger<RegistrationFailures>.Instance);
    }

    // Häufigste Ursache ist eine nicht erreichbare Datenbank: Der Vermerk muss warten können.
    [Test]
    public async Task WithoutDatabase_TheRecordWaits()
    {
        var failures = Create(out var provider);
        await using var _ = provider;
        failures.Add(new TimeoutException("a@example.test"));

        await Assert.That(() => failures.FlushAsync(CancellationToken.None)).ThrowsException();
        await Assert.That(failures.Pending).IsEqualTo(1);
    }

    [Test]
    public async Task WaitingRecords_AreLimited()
    {
        var failures = Create(out var provider);
        await using var _ = provider;

        for (var i = 0; i < 1500; i++) failures.Add(new TimeoutException());

        await Assert.That(failures.Pending).IsEqualTo(1000);
    }
}
```
- [ ] **Step 2:** rot sehen.
- [ ] **Step 3:** `Infrastructure/Delivery/FailedRegistration.cs`:

```csharp
namespace App.Infrastructure.Delivery;

/// <summary>Bewusst nur Zeitpunkt und Art: keine Adresse, kein Passwort, kein Fehlertext.</summary>
public sealed class FailedRegistration
{
    public long Id { get; set; }
    public DateTimeOffset At { get; set; }
    public required string Error { get; set; }
}
```
`Infrastructure/Delivery/RegistrationFailures.cs`:

```csharp
using System.Collections.Concurrent;
using App.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace App.Infrastructure.Delivery;

/// <summary>Hält gescheiterte Registrierungen fest, sobald wieder gespeichert werden kann.</summary>
public sealed class RegistrationFailures(IServiceScopeFactory scopes, TimeProvider time,
    ILogger<RegistrationFailures> logger) : BackgroundService
{
    private const int Capacity = 1000;
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan Retention = TimeSpan.FromDays(7);
    private readonly ConcurrentQueue<FailedRegistration> _pending = new();

    public int Pending => _pending.Count;

    public void Add(Exception error)
    {
        if (_pending.Count < Capacity) _pending.Enqueue(new() { At = time.GetUtcNow(), Error = error.GetType().Name });
    }

    /// <summary>Speichert Wartendes und löscht Abgelaufenes. Aus der Warteschlange erst nach Erfolg.</summary>
    public async Task FlushAsync(CancellationToken ct)
    {
        using var scope = scopes.CreateScope();
        var database = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var batch = _pending.ToArray();
        if (batch.Length > 0)
        {
            database.FailedRegistrations.AddRange(batch);
            await database.SaveChangesAsync(ct);
            for (var i = 0; i < batch.Length; i++) _pending.TryDequeue(out _);
        }
        var cutoff = time.GetUtcNow() - Retention;
        await database.FailedRegistrations.Where(f => f.At < cutoff).ExecuteDeleteAsync(ct);
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            await Task.Delay(Interval, time, stoppingToken);
            try { await FlushAsync(stoppingToken); }
            // Ein Fehler darf die Anwendung nicht beenden; der nächste Lauf versucht es erneut.
            catch (Exception e) when (e is not OperationCanceledException)
            {
                logger.LogError(e, "Gescheiterte Registrierungen konnten nicht festgehalten werden.");
            }
        }
    }
}
```
`AppDbContext`: `public DbSet<FailedRegistration> FailedRegistrations => Set<FailedRegistration>();` und

```csharp
builder.Entity<FailedRegistration>(entity =>
{
    entity.ToTable("FailedRegistrations");
    entity.Property(f => f.Error).HasMaxLength(100);
    entity.HasIndex(f => f.At);
});
```
`ASPNETCORE_ENVIRONMENT=Development dotnet ef migrations add AddFailedRegistrations --project src/Infrastructure --startup-project src/Api --output-dir Migrations`; Migration prüfen: nur diese Tabelle und ihr Index.
`AddInfrastructure`: `builder.Services.AddSingleton<RegistrationFailures>();` und neben `UnknownSignInCleanup` (nur mit Connection String) `builder.Services.AddHostedService(s => s.GetRequiredService<RegistrationFailures>());`.
`DeliveryPolicy`: vor dem allgemeinen Verwerfen

```csharp
if (chain.MessageType == typeof(CompleteRegistration))
{
    chain.OnAnyException().Discard().And((runtime, _, error) =>
    {
        runtime.Services.GetRequiredService<RegistrationFailures>().Add(error);
        return ValueTask.CompletedTask;
    });
    continue;
}
```
(`runtime.Services` ist nicht erprobt; fehlt es, die Instanz beim Anlegen der Richtlinie übergeben.)
- [ ] **Step 4:** Tests grün (bis auf `SpecCoverageTests`).

### Task 5: Befehle für den Betrieb

**Interfaces – Produces:** `DeliveryItem(string Kind, DateTimeOffset Since)`, `DeliverySnapshot(open, failed, registrations)`, `DeliveryReport.Evaluate(snapshot, now)` → `(bool Healthy, IReadOnlyList<string> Lines)`; `DeliveryCommands.Names`, `Task<int> DeliveryCommands.RunAsync(string command, IConfiguration, TextWriter? output = null, TimeProvider? time = null)`; `byte[] DeliveryCommands.Renew(byte[] data, DateTimeOffset now)`.

- [ ] **Step 1: Rote Tests.** `Tests/Application.Tests/DeliveryReportTests.cs`:

```csharp
using App.Application.Features.Delivery;

namespace App.Application.Tests;

public class DeliveryReportTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 27, 12, 0, 0, TimeSpan.Zero);

    private static DeliveryItem Item(string kind, int minutes) => new(kind, Now.AddMinutes(-minutes));

    [Test]
    public async Task NothingFailedOrStuck_IsHealthy()
    {
        var (healthy, _) = DeliveryReport.Evaluate(new([Item("LockedOut", 15)], [], []), Now);

        await Assert.That(healthy).IsTrue();
    }

    [Test]
    public async Task MailOpenForMoreThan15Minutes_IsReported()
    {
        var (healthy, lines) = DeliveryReport.Evaluate(new([Item("PasswordReset", 16)], [], []), Now);

        await Assert.That(healthy).IsFalse();
        await Assert.That(string.Join('\n', lines)).Contains("PasswordReset: 1").And.Contains("16 min");
    }

    [Test]
    public async Task Failures_AreCountedByKind_WithTheOldestAge()
    {
        var (healthy, lines) = DeliveryReport.Evaluate(new([],
            [Item("PasskeyAdded", 5), Item("PasskeyAdded", 90)], [Item("TimeoutException", 2)]), Now);

        await Assert.That(healthy).IsFalse();
        var text = string.Join('\n', lines);
        await Assert.That(text).Contains("Gescheiterte Nachrichten, PasskeyAdded: 2, älteste 90 min");
        await Assert.That(text).Contains("Gescheiterte Registrierungen, TimeoutException: 1, älteste 2 min");
    }
}
```
`Tests/Api.Tests/DeliveryCommandTests.cs`:

```csharp
using System.Text;
using App.Api.Operations;
using Microsoft.Extensions.Configuration;

namespace App.Api.Tests;

public class DeliveryCommandTests
{
    private static IConfiguration Unreachable() => new ConfigurationBuilder().AddInMemoryCollection(
        new Dictionary<string, string?>
        {
            ["ConnectionStrings:appdb"] = "Host=127.0.0.1;Port=1;Database=appdb;Username=u;Password=sehr-geheim;Timeout=1",
        }).Build();

    [Test]
    [Arguments("delivery-check")]
    [Arguments("delivery-retry")]
    [Arguments("delivery-discard")]
    public async Task WithoutDatabase_ExitsTwo(string command)
    {
        var output = new StringWriter();

        var code = await DeliveryCommands.RunAsync(command, Unreachable(), output);

        await Assert.That(code).IsEqualTo(2);
        await Assert.That(output.ToString()).Contains("nicht möglich").And.DoesNotContain("sehr-geheim");
    }

    // Ohne neuen Zeitpunkt gäbe die Anwendung eine alte Nachricht beim ersten Fehler sofort wieder auf.
    [Test]
    public async Task Renewing_StartsANewWindow_AndKeepsTheContent()
    {
        var old = Encoding.UTF8.GetBytes(
            """{"kind":1,"to":"a@example.test","languageCode":"de","accountId":"x","acceptedAt":"2026-01-01T00:00:00+00:00"}""");

        var renewed = Encoding.UTF8.GetString(DeliveryCommands.Renew(old, new(2026, 11, 27, 12, 0, 0, TimeSpan.Zero)));

        await Assert.That(renewed).Contains("2026-11-27T12:00:00").And.Contains("a@example.test").And.Contains("\"kind\":1");
    }
}
```
- [ ] **Step 2:** rot sehen.
- [ ] **Step 3:** `Application/Features/Delivery/DeliveryReport.cs`:

```csharp
namespace App.Application.Features.Delivery;

/// <summary>Bewusst nur Art und Zeitpunkt: Die Ausgabe darf keine Adressen oder Kennungen enthalten.</summary>
public record DeliveryItem(string Kind, DateTimeOffset Since);

public record DeliverySnapshot(IReadOnlyList<DeliveryItem> OpenMails, IReadOnlyList<DeliveryItem> FailedMails,
    IReadOnlyList<DeliveryItem> FailedRegistrations);

public static class DeliveryReport
{
    public static readonly TimeSpan StuckAfter = TimeSpan.FromMinutes(15);

    public static (bool Healthy, IReadOnlyList<string> Lines) Evaluate(DeliverySnapshot snapshot, DateTimeOffset now)
    {
        var lines = new List<string>();
        void Add(string title, IEnumerable<DeliveryItem> items) => lines.AddRange(items.GroupBy(i => i.Kind)
            .OrderBy(g => g.Key, StringComparer.Ordinal)
            .Select(g => $"{title}, {g.Key}: {g.Count()}, älteste {(int)(now - g.Min(i => i.Since)).TotalMinutes} min"));

        Add("Gescheiterte Nachrichten", snapshot.FailedMails);
        Add("Festhängende Nachrichten", snapshot.OpenMails.Where(m => now - m.Since > StuckAfter));
        Add("Gescheiterte Registrierungen", snapshot.FailedRegistrations);
        var healthy = lines.Count == 0;
        if (healthy) lines.Add($"Zustellung in Ordnung. Offene Nachrichten: {snapshot.OpenMails.Count}.");
        return (healthy, lines);
    }
}
```
`Api/Operations/DeliveryCommands.cs`:

```csharp
using System.Text.Json;
using App.Api.Delivery;
using App.Application.Features.Delivery;
using App.Application.Features.Mail;
using App.Infrastructure;
using App.Infrastructure.Identity;
using JasperFx.Core;
using Microsoft.EntityFrameworkCore;
using Wolverine;
using Wolverine.Persistence.Durability;
using Wolverine.Persistence.Durability.DeadLetterManagement;

namespace App.Api.Operations;

/// <summary>Befehle für den Betrieb, im Container der API. Von außen nicht erreichbar.</summary>
public static class DeliveryCommands
{
    public static readonly string[] Names = ["delivery-check", "delivery-retry", "delivery-discard"];

    // Der Standard ist 100; mehr Einträge fielen sonst unbemerkt weg.
    private const int PageSize = 1000;

    public static async Task<int> RunAsync(string command, IConfiguration configuration, TextWriter? output = null,
        TimeProvider? time = null)
    {
        output ??= Console.Out;
        time ??= TimeProvider.System;
        try
        {
            var connection = configuration.GetConnectionString("appdb")!;
            using var storage = DeliverySetup.StorageHost(connection);
            var store = storage.Services.GetRequiredService<IMessageStore>();
            var services = new ServiceCollection().AddLogging();
            services.AddDbContext<AppDbContext>(o => o.UseNpgsql(connection));
            services.AddAccountIdentity();
            await using var provider = services.BuildServiceProvider();
            await using var scope = provider.CreateAsyncScope();
            var database = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            // Zuerst eine eigene Abfrage: Ohne Datenbank soll nichts anderes versucht werden.
            var registrations = await database.FailedRegistrations.AsNoTracking().ToListAsync();

            switch (command)
            {
                case "delivery-check":
                    var open = (await store.Admin.AllIncomingAsync()).Where(e => e.Status != EnvelopeStatus.Handled)
                        .Select(e => Read(e.Data!)).Select(m => new DeliveryItem(m.Kind.ToString(), m.AcceptedAt)).ToList();
                    var failed = (await store.DeadLetters.QueryAsync(Failed(10_000), default)).Envelopes
                        .Select(l => new DeliveryItem(Read(l.Envelope.Data!).Kind.ToString(), l.FailedAt ?? l.SentAt)).ToList();
                    var (healthy, lines) = DeliveryReport.Evaluate(new(open, failed,
                        [.. registrations.Select(r => new DeliveryItem(r.Error, r.At))]), time.GetUtcNow());
                    foreach (var line in lines) await output.WriteLineAsync(line);
                    return healthy ? 0 : 1;

                case "delivery-retry":
                    var seen = new HashSet<Guid>();
                    while (true)
                    {
                        var page = (await store.DeadLetters.QueryAsync(Failed(PageSize), default)).Envelopes
                            .Where(l => seen.Add(l.Id)).ToList();
                        if (page.Count == 0) break;
                        foreach (var letter in page)
                            await store.DeadLetters.EditAndReplayAsync(
                                letter.Id, Renew(letter.Envelope.Data!, time.GetUtcNow()), default);
                    }
                    await output.WriteLineAsync($"Erneut eingestellt: {seen.Count}.");
                    return 0;

                case "delivery-discard":
                    await store.DeadLetters.DiscardAsync(new DeadLetterEnvelopeQuery(TimeRange.AllTime()), default);
                    var removed = await database.FailedRegistrations.ExecuteDeleteAsync();
                    await output.WriteLineAsync($"Gescheitertes verworfen (Registrierungen: {removed}).");
                    return 0;

                default:
                    throw new InvalidOperationException("Unbekannter Befehl.");
            }
        }
        catch (Exception e)
        {
            await output.WriteLineAsync($"Prüfung oder Änderung nicht möglich: {Commands.Describe(e)}");
            return 2;
        }
    }

    // Bereits erneut Eingestelltes zählt nicht mehr als gescheitert.
    private static DeadLetterEnvelopeQuery Failed(int size) =>
        new(TimeRange.AllTime()) { PageSize = size, Replayable = false };

    private static AccountMail Read(byte[] data) =>
        JsonSerializer.Deserialize<AccountMail>(data, JsonSerializerOptions.Web)
        ?? throw new InvalidOperationException("Gespeicherte Nachricht ist nicht lesbar.");

    /// <summary>Dieselbe Nachricht mit neuer Frist.</summary>
    public static byte[] Renew(byte[] data, DateTimeOffset now) =>
        JsonSerializer.SerializeToUtf8Bytes(Read(data) with { AcceptedAt = now }, JsonSerializerOptions.Web);
}
```
`Commands.Describe` wird `internal`. `Program.cs`: Der Befehlszweig nimmt zusätzlich `DeliveryCommands.Names` an:

```csharp
if (args is [var command] && (command is "migrate" or "healthcheck" || DeliveryCommands.Names.Contains(command)))
```
mit Verteilung auf `MigrateAsync`, `CheckAsync` und `DeliveryCommands.RunAsync(command, settings)`.
Liefert `Replayable = false` nicht das Erwartete, nach `l.Replayable` im Speicher filtern und das als Abweichung festhalten.
- [ ] **Step 4:** Tests grün. **Gegenprobe:** in `Renew` `with { AcceptedAt = now }` entfernen → `Renewing_…` rot.

### Task 6: Betriebstests

**Files:** Create: `Tests/Deployment/DeliveryTests.cs`; Modify: `Stack.cs`, `Mailpit.cs`, `compose.test.yaml`, `DatabaseTests.cs` (`SqlAsync`, `AdminSqlAsync`, `ApiAccountAsync` werden `internal static`).

- [ ] **Step 1:** `compose.test.yaml`, Dienst `mail`: `MP_SMTP_ALLOWED_RECIPIENTS: "${MAIL_ALLOWED:-@example\\.test$$}"`. `Mailpit.LinkAsync` bekommt `TimeSpan? within = null` (Standard 30 s). `Stack`:

```csharp
public Task<CommandResult> DeliveryAsync(string command) =>
    ComposeAsync(["exec", "-T", "api", "dotnet", "/app/Api.dll", command]);

/// <summary>Mailserver stoppen oder neu starten; sein Postfach liegt im Arbeitsspeicher.</summary>
public Task StopMailAsync() => RequireAsync("stop", "mail");

public async Task StartMailAsync(IReadOnlyDictionary<string, string>? environment = null)
{
    var result = await ComposeAsync(["up", "-d", "--no-deps", "--force-recreate", "mail"], environment);
    if (result.Code != 0) throw new InvalidOperationException($"Mailserver startet nicht:\n{result.Output}");
}
```
- [ ] **Step 2: `DeliveryTests.cs`**

```csharp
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
```
- [ ] **Step 3:** `dotnet test --project Tests/Deployment` grün. Vorhandene `MailTests` an den neuen Wiederholungsweg anpassen, wo sie auf Logtexte prüfen; ihre Aussagen (nichts wird versendet, Fehler im Log, kein Passwort) bleiben. Lehnt Mailpit fremde Empfänger nicht mit 5xx ab, **anhalten und fragen**.
- [ ] **Step 4: Gegenproben,** je einzeln:
  (a) in `DeliveryPolicy` das Verwerfen entfernen (allgemein und für die Registrierung) → `FailedRegistration_…` rot (Adresse gespeichert);
  (b) `UseDurableInbox()` entfernen → `Restart_DeliversOpenMail` rot;
  (c) Regel für `DeliveryFailedException` entfernen → `RejectedRecipient_…` rot;
  (d) in `SmtpMailSender` den `catch` für Ablehnungen entfernen → `RejectedRecipient_…` rot;
  (e) `DeadLetterQueueExpirationEnabled = false` → `ExpiredFailures_AreDeleted` rot;
  (f) Aufruf `Admin.MigrateAsync()` in `Commands` entfernen → Start rot;
  (g) in `DeliveryCommands` `delivery-discard` ohne `DiscardAsync` → `Discard_RemovesFailures` rot.

### Task 7: Messung, Zuordnung, Doku, Abschluss

- [ ] **Step 1: Zeitverhalten messen.** Wegwerf-Skript im Scratchpad gegen eine lokale Aspire-Instanz **ohne** Volume (`Persistence:UseVolume=false`, in der Entwicklung erhöhtes Rate Limit): je 40 neue bestätigte Konten und 40 unbekannte Adressen, je 4 Fehlversuche, dann den 5. messen, Reihenfolge je Runde abwechselnd. **Vorab festgelegtes Kriterium** (über alle Runden): Verhältnis der Mediane vorhanden/unbekannt zwischen 0,9 und 1,1 **und** Anteil der Runden, in denen „vorhanden“ langsamer war, zwischen 35 und 65 %. Verfehlt: **anhalten und fragen**. Zum Vergleich dieselbe Messung mit `QueueAsync` statt `DeferAsync` (Gegenprobe der Messung; ihr Ergebnis nur festhalten).
- [ ] **Step 2: `Tests/spec-coverage.md`,** 19 Zeilen:

| Scenario | Datei | Test |
|---|---|---|
| Neustart bei offener Nachricht | `Tests/Deployment/DeliveryTests.cs` | `Restart_DeliversOpenMail` |
| Mailserver nimmt vorübergehend nicht an | `Tests/Deployment/DeliveryTests.cs` | `TransientRejection_IsDeliveredLater` |
| Mailserver lehnt die Nachricht endgültig ab | `Tests/Deployment/DeliveryTests.cs` | `RejectedRecipient_FailsAtOnce_AndTheCheckReportsIt` |
| Zustellung wird nach der Frist aufgegeben | `Tests/Application.Tests/AccountMailHandlerTests.cs` | `AfterTheWindow_DeliveryFails` |
| Zugestellte Nachricht bleibt nicht gespeichert | `Tests/Deployment/DeliveryTests.cs` | `DeliveredMail_IsRemovedWithinAnHour` |
| Gespeicherte Nachricht enthält kein Token | `Tests/Deployment/DeliveryTests.cs` | `StoredMails_ContainNoSecrets_AndTheDelayedLinkWorks` |
| Verzögerter Link funktioniert | `Tests/Deployment/DeliveryTests.cs` | `StoredMails_ContainNoSecrets_AndTheDelayedLinkWorks` |
| Anlass ist inzwischen entfallen | `Tests/Deployment/DeliveryTests.cs` | `ObsoleteConfirmation_IsNotSent` |
| Registrierung wird nicht gespeichert | `Tests/Deployment/DeliveryTests.cs` | `FailedRegistration_IsReported_WithoutAddressOrPassword` |
| Sperrende Anmeldung verrät das Konto nicht | `Tests/Application.Tests/LockoutMailTests.cs` | `SlowStorage_DoesNotDelayTheLockingSignIn` |
| Nichts zu melden | `Tests/Deployment/DeliveryTests.cs` | `NothingToReport_ExitsZero` |
| Gescheiterte Zustellung wird gemeldet | `Tests/Deployment/DeliveryTests.cs` | `RejectedRecipient_FailsAtOnce_AndTheCheckReportsIt` |
| Festhängende Nachricht wird gemeldet | `Tests/Application.Tests/DeliveryReportTests.cs` | `MailOpenForMoreThan15Minutes_IsReported` |
| Gescheiterte Registrierung wird gemeldet | `Tests/Deployment/DeliveryTests.cs` | `FailedRegistration_IsReported_WithoutAddressOrPassword` |
| Prüfung ist nicht möglich | `Tests/Api.Tests/DeliveryCommandTests.cs` | `WithoutDatabase_ExitsTwo` |
| Nach behobener Störung erneut zustellen | `Tests/Deployment/DeliveryTests.cs` | `Retry_AfterTheFix_Delivers` |
| Gescheitertes verwerfen | `Tests/Deployment/DeliveryTests.cs` | `Discard_RemovesFailures` |
| Gescheitertes läuft ab | `Tests/Deployment/DeliveryTests.cs` | `ExpiredFailures_AreDeleted` |
| Zustellung mit eingeschränkten Rechten | `Tests/Deployment/DeliveryTests.cs` | `DeliveryWorks_WithRestrictedRights` |

- [ ] **Step 3: Ressourcen.** Während der Betriebstests `docker stats` mitschreiben, **auch während eines Befehls** (zweiter .NET-Prozess im API-Container, Grenze 768 MiB, 300 Prozesse). Über 60 %: Grenze anheben und begründen.
- [ ] **Step 4: Doku.** ADR `docs/adr/0010-dauerhafte-zustellung.md` (Entscheidungen des Product Owners, Befund zu gespeicherten Passwörtern mit beiden Schutzschichten, Absicht statt Link, Frist über Annahmezeitpunkt, Schema `public`, Solo, Start braucht Datenbank, Verworfenes, Grenzen). ADR 0007 um den Verweis ergänzen. README „Zielbetrieb“: Abschnitt „Zustellung überwachen“ mit den drei Befehlen, Exitcodes und diesem Beispiel für cron, dazu der Hinweis, dass jeder Exitcode ungleich 0 alarmieren soll:

```bash
*/5 * * * * cd /pfad/zum/repository && docker compose -f deploy/compose.yaml --env-file deploy/.env exec -T api dotnet /app/Api.dll delivery-check || <eigene Benachrichtigung>
```
Außerdem Fristen, Grenzen aus den Annahmen, Aktualisieren aus Etappe 2 (der Startbefehl genügt). `Tests/Deployment`-Hinweis, Checkliste (Etappe 3 umgesetzt, nicht abgenommen; L4 neu bewerten), Review-Eintrag L4, `backend-agent`- und `sec-agent`-Skill um die Erfahrung zu gespeicherten gescheiterten Nachrichten ergänzen. Spec: Status, DoD. Plan: Ergebnisse und Abweichungen.
- [ ] **Step 5: Entwicklung.** `aspire start` mit vorhandenem Volume: API healthy, Anmeldeseite 200, `admin@example.test` nur lesend unverändert, neue Migration vorhanden, `aspire stop`.
- [ ] **Step 6:** `scripts/verify.sh` zweimal vollständig grün. Keine `app-prod`-Container oder -Volumes übrig, `app-postgres-data` vorhanden. Änderungen auf Geheimnisse prüfen. **Commits:** `feat: make mail delivery durable` (Code, Betrieb, Tests, Spec) und `docs: record stage 18 results`.

## Was danach offen bleibt
Etappe 4 (Sicherung mit getesteter Wiederherstellung, Aufbewahrung der Logs, Betriebshandbuch, Lasttest). Die Sicherung muss die gespeicherten Adressen mitbedenken. Weiter offen: Nachricht und Änderung nicht in einer Transaktion; Registrierungen und anonyme Anforderungen gehen bei einem Neustart verloren; eine Instanz; der Betrieb muss den Prüfbefehl selbst aufrufen.

## Ergebnisse (2026-11-28)
- `scripts/verify.sh` zweimal vollständig grün: je 583 Tests (`App.slnx`), 176 Frontend-Tests, 47 Betriebstests.
- Gegenproben rot: `QueueAsync` statt `DeferAsync`; `[JsonIgnore]` entfernt; `UseDurableInbox` entfernt (Struktur- und Betriebstest); `Renew` ohne neuen Zeitpunkt; Betriebstests a bis g. Bei e legt Wolverine ohne Ablaufregel die Spalte `expires` gar nicht an; die falsche Dauer fängt zusätzlich `Storage_UsesTheSpecifiedPeriods`.
- Zeitmessung (40 Runden): mit Aufschieben Verhältnis 1,009, vorhanden langsamer 58 % (erfüllt); ohne Aufschieben 1,010, 55 % (ebenfalls erfüllt). **Die Messung unterscheidet die Varianten nicht.**
- Höchster Verbrauch während der Betriebstests einschließlich der Befehle (`docker stats`, 216 bis 229 Messungen): API 410 von 768 MiB (53 %), 63 von 300 Prozessen; Datenbank 53 MiB; Eingang 20 MiB. Grenzen unverändert. Kein Lasttest.
- Keine neuen Datenbankrechte. Beim Wiederherstellen kam nichts Neues in den Paket-Cache.
- `aspire start` mit vorhandenem Volume: API healthy, Anmeldeseite 200, `admin@example.test` unverändert, Migration `AddFailedRegistrations` und die neuen Tabellen hinzugekommen.
- Die im Plan als nicht erprobt genannten Punkte: `PreviewSubscriptions`, `runtime.Services`, `Replayable = false` und die Empfängerliste von Mailpit funktionierten wie angenommen.

## Abweichungen vom Plan
- **`PublishAsync` wirft nicht, wenn das Speichern scheitert** (4 Versuche, dann verworfen und im Log vermerkt). Die Anfrage bleibt erfolgreich; der befürchtete Haltefall trat nicht ein. Der geplante `catch` in `WolverineMailOutbox` entfiel; neuer Test `FailedStorage_DoesNotFailTheCompletedChange`.
- Gegenprobe a: Statt das Verwerfen ganz zu entfernen (dann fiele auch der Vermerk weg und der Test wäre aus dem falschen Grund rot), wurde es durch Speichern ersetzt.
- Der Test `WrongCredentials_AreNotRetried` wurde umgekehrt: Eine falsche Anmeldung ist nicht mehr endgültig.
- Fehler im ersten vollständigen Betriebstestlauf: `Restart_DeliversOpenMail` brach mit `ResponseEnded` ab. Ursache: `StartMailAsync` wartete nicht auf den Mailserver, während Docker am Anschluss schon annahm. Mit künstlich um 3 s verzögertem Start reproduziert, mit `--wait` behoben und erneut geprüft.
- Ein doppelter Gesamtlauf wurde durch das Ende der Sitzung abgebrochen und vollständig wiederholt.
