# Konto löschen und Datenexport – Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Inhaber laden ihre Daten herunter und lassen ihr Konto mit 14 Tagen Bedenkzeit löschen; der Betrieb erfährt, wenn Löschungen ausbleiben.

**Architecture:** Die Löschfrist ist ein Zustand am Konto (drei neue Spalten an `AspNetUsers`, wie schon `BlockedAt`), unabhängig von Sperren. Application hält Antrag, Widerruf, Löschung und Export hinter Ports (`IAccountDeletionStore`, `IPendingMail`, `IMessageHistory`, `IAccountExport`); Infrastructure setzt sie mit EF Core um, Api liefert Endpoints, einen Hintergrunddienst und den Prüfbefehl, Angular einen Abschnitt im Profil und eine Seite zum Widerruf.

**Tech Stack:** .NET 11, ASP.NET Core Identity, EF Core/PostgreSQL, Wolverine, Angular 22, Bootstrap 6, TUnit, Reqnroll, Vitest, Docker Compose.

**Spec:** `UserStories/archive/2026-12-17-account-deletion-export.openspec.md` (Annahmen werden mit der Freigabe dieses Plans bestätigt).

## Global Constraints
- Branch `feature/account-deletion-export` (von `main`). **Nicht pushen, nicht mergen, nichts deployen,** bis der User es verlangt; danach über einen Pull Request. Conventional Commits mit `Co-Authored-By: Claude Sonnet 5.5 <noreply@anthropic.com>`. Commit nur nach grünem Lauf (`&&`).
- Test vor Implementierung, jeden neuen Test zuerst rot sehen. Alle Tests in `Tests/`.
- Keine hardcodierten sichtbaren Texte; DE und EN; per Tastatur bedienbar.
- Keine Passwörter, Codes, Tokens, Links, Adressen oder Kennungen in Befehlsausgaben; die Löschzeile im Log nennt **nur die Kennung**. Jede Nachricht überschreibt `ToString()`.
- **Ein** Schemaschritt (neue Migration `AddAccountDeletion`; bestehende Migrationen nie editieren). Keine neuen Datenbankrechte (`ApiRoleGrants` erfasst neue Tabellen), keine neuen Pakete oder Images. Sonst anhalten und fragen.
- `AccountMailKind` nur **am Ende** erweitern: Gespeicherte Nachrichten enthalten die Zahl (bisher 16 = `SignedOutEverywhere`).
- Der Widerrufslink entsteht erst bei der Zustellung und steht nie in gespeicherten Nachrichten.
- `app-postgres-data` enthält ein echtes lokales Konto: nicht anfassen, **nie löschen**. Gegenproben **nur in einer Kopie**; Ansichten und Löschtests nur mit `Persistence__UseVolume=false`. Gesperrte Löschbefehle nicht umgehen. Keine Zertifikatsprüfung abschalten (kein `curl -k`).

## Beim Planen am Code nachgesehen
- **Anmeldung:** `SignInWithPassword` weist Gesperrte und Unbestätigte mit derselben Antwort ab; Passkey- und Zweitfaktor-Anmeldung münden in `SessionService.StartAsync`, das `BlockedAt` prüft. Dort und in `AccountSignInManager.ValidateSecurityStampAsync` kommt die Löschfrist dazu, damit jeder Weg erfasst ist.
- **Exklusivität:** `IAdministrationStore.ExclusiveAsync(targetId, …)` hält eine Transaktion mit Advisory-Lock (alle Rollen- und Sperränderungen) und sperrt die Kontozeile. Antrag und Löschung laufen darin; so ist „letzter Administrator“ auch bei gleichzeitigen Anträgen geschützt.
- **Letzter Administrator:** Heute schützt die Regel „Akteur muss aktiver Administrator sein, kein Eigenzugriff“. Ein Konto in der Löschfrist zählt **nicht** mehr als aktiv (`IsActiveAdministratorAsync` bekommt `DeletionDueAt == null`). Dass beim Fälligwerden doch kein anderer Administrator da ist, ist nur über direkte Datenbankeingriffe erreichbar; die Prüfung bleibt als Absicherung und wird so getestet.
- **Starke Anmeldung:** `RecentAuthenticationFilter` prüft nur die Frische; `AdminFactorProtectionFilter` ist an die Rolle Administrator gebunden. Neu: `StrongWhenFactorsFilter` (Konto mit Passkey oder 2FA verlangt starke Sitzung). Ein Konto nur mit Passwort kann nie stark angemeldet sein; die Spec ist entsprechend korrigiert.
- **Links:** `AccountMailHandler.LinkAsync` baut Links erst bei der Zustellung (`Confirmation`, `PasswordReset`) und gibt `null`, wenn der Anlass entfallen ist. Der Widerrufslink folgt dem Muster; sein Wert ist ein `ITimeLimitedDataProtector`-Token mit Ablauf = Fälligkeit und dem Inhalt „Konto|Löschkennung“. Er hängt **nicht** am Security Stamp (sonst entwertete ein Zurücksetzen des Passworts ihn) und wird durch das Löschen der Löschkennung beim Widerruf einmalig.
- **Nachrichten ohne `AccountId`:** Die meisten `AccountMail` tragen `AccountId = null`. Der Verlauf ordnet deshalb über die Adresse zu (`FindByEmailAsync`), außer die Nachricht trägt eine Kennung.
- **Wartende Nachrichten** liegen als Wolverine-Eingangsbox in PostgreSQL; ihr Inhalt ist `AccountMail`-JSON (`DeliveryCommands.Read`). Entfernen nach Empfänger heißt: lesen, nach `To` filtern, über die Eingangsbox löschen. **Die API dafür ist nicht geprüft (Task 0).**
- **Zeit in Tests:** Specs und Deployment bewegen die Uhr nicht. Die Fälligkeit wird in Steps per SQL in die Vergangenheit gesetzt (Muster: `AdminFixture`, `app.GetConnectionStringAsync("appdb")`); der Dienst bekommt `Deletion:Interval` (nur kürzer als 1 Stunde zulässig, wie `Auth:SecurityStampInterval`), im Specs-Lauf 1 s. Die Frist selbst (14 Tage) ist **nicht** konfigurierbar.
- Nichts davon ist erprobt; der Plancode ist nicht gebaut. Namen der Fakes beim Ausführen an `Tests/Application.Tests/Fakes.cs` angleichen.

## Dateien
| Datei | Zweck |
|---|---|
| `src/Domain/Accounts/AccountDeletion.cs` (neu) | Frist, Fälligkeit, Entscheidung zum Antrag |
| `src/Application/Abstractions/{IAccountDeletionStore,IPendingMail,IMessageHistory,IAccountExport}.cs` (neu), `IAdministrationStore.cs`, `IAccountDirectory.cs` (`AccountRef`) | Ports |
| `src/Application/Features/Account/{RequestAccountDeletion,CancelAccountDeletion,ProcessDueDeletions,ExportAccount}.cs` (neu), `Features/Session/SignInWithPassword.cs`, `Features/Mail/{AccountMail,AccountMailHandler,MailTexts}.cs` | Anwendungsfälle, Nachrichten |
| `src/Infrastructure/Identity/{ApplicationUser,AppDbContext,AccountDeletionStore,AccountExport,MessageHistory,AdministrationStore,SessionService,AccountSignInManager,AccountDirectory}.cs`, `Migrations/*AddAccountDeletion*`, `DependencyInjection.cs` | Umsetzung, Schema |
| `src/Api/Endpoints/AccountEndpoints.cs` (neu), `Security/StrongWhenFactorsFilter.cs` (neu), `Operations/DeletionCommands.cs` (neu), `Delivery/WolverinePendingMail.cs` (neu), `AccountDeletionService.cs` (neu), `Program.cs` | Endpoints, Dienst, Befehl |
| `src/web/src/app/features/profile/account.section.ts` (neu), `profile.page.ts`, `features/session/cancel-deletion.page.{ts,html}` (neu), `app.routes.ts`, `login.page.{ts,html}`, `public/i18n/{de,en}.json`, `styles.scss` | Oberfläche |
| `Tests/Domain.Tests/AccountDeletionTests.cs`, `Tests/Application.Tests/{AccountDeletionTests,DeletionProcessingTests,AccountExportTests,MessageHistoryTests}.cs`, `Tests/Specs/Features/KontoLoeschen.feature` + `Steps/AccountDeletionSteps.cs`, `Tests/Api.Tests/{DeletionCommandTests,AccountEndpointTests}.cs`, `Tests/Deployment/DeletionCommandStackTests.cs`, `Tests/web/account-deletion.spec.ts` + angepasste, `Tests/spec-coverage.md`, `Tests/Domain.Tests/Repository/OperationsHandbookTests.cs` | Tests |
| `docs/betrieb/handbuch.md`, `docs/security/{production-checklist,review-2026-11}.md`, `docs/adr/0013-konto-loeschen.md` (neu) | Doku |

## Abdeckung: Scenario → Test
Namen der Scenarios stehen wörtlich in der Spec. **F** = `KontoLoeschen.feature` (Reqnroll), **A** = `Application.Tests`, **P** = `Api.Tests`, **D** = `Deployment`, **W** = `Tests/web`, **S** = Zeile in `Tests/spec-coverage.md`.

| Requirement | Scenarios | Ort |
|---|---|---|
| Löschung beantragen | Löschung beantragen · Antrag ohne frische Anmeldung · Antrag ohne starke Anmeldung · Antrag ohne Anmeldung · Anmelden in der Löschfrist · Zurückgesetztes Passwort hebt die Löschfrist nicht auf · Zweiter Antrag verschiebt nichts · Entsperren hebt die Löschfrist nicht auf | F (alle acht) |
| | Rückfrage zum Löschen abbrechen | W + S |
| Löschung widerrufen | Löschung widerrufen · Widerrufslink ohne richtiges Passwort · Link zweimal verwendet · Link nach dem Zeitpunkt · Link verändert | F |
| | Link steht nicht in gespeicherten Nachrichten | A + S |
| Löschung durchführen | Konto wird gelöscht · Abschlussnachricht · Admin-Protokoll bleibt · Adresse wieder frei · Nachholen nach Ausfall · Noch nicht fälliges Konto bleibt | F |
| | Löschen scheitert · Log enthält keine Adresse | A + S |
| Letzter Administrator | Letzter Administrator beantragt die Löschung · Zwei Administratoren beantragen gleichzeitig · Ein weiterer Administrator ist vorhanden · Der andere Administrator ist inzwischen weg | F (gleichzeitig: deterministisch, siehe Task 3) |
| Datenexport | Eigene Daten herunterladen · Export enthält keine Geheimnisse · Export ohne frische Anmeldung · Export ohne Anmeldung · Fremde Daten · Antwort wird nicht zwischengespeichert · Zu viele Exporte | F (die ersten sechs) · P (Zu viele Exporte) |
| Nachrichtenverlauf | Zugestellte Nachricht erscheint im Verlauf · Verlauf enthält keine Inhalte · Zugestellte Nachricht bleibt weiterhin nicht gespeichert · Vermerken scheitert · Verlauf endet mit dem Konto | A (+ F für „endet mit dem Konto“ und „erscheint“) |
| Prüfbefehl für Löschungen | Keine überfälligen Löschungen · Überfällige Löschung wird gemeldet · Letzter Administrator wird gemeldet · Prüfung der Löschungen ist nicht möglich | P (+ D für die Container-Kette) |

**Titel sind eindeutig:** Fünf Titel der Spec wurden gegenüber dem ersten Entwurf geändert, weil sie in den dauerhaften Specs schon vorkamen; `EveryScenario_HasATest` hätte sie sonst über die alten Tests als abgedeckt gewertet.

**Regel:** Ein Scenario ist erst abgedeckt, wenn `EveryScenario_HasATest` grün ist. Titel in `.feature` und in `Tests/spec-coverage.md` stehen **wörtlich** wie in der Spec.

---

### Task 0: Voraussetzungen

- [ ] **Step 1:** `git branch --show-current` ergibt `feature/account-deletion-export`; `git status --short` zeigt nur `UserStories/account-deletion-export.openspec.md` und diesen Plan.
- [ ] **Step 2: Wolverine-Eingangsbox prüfen.** In einem Wegwerf-Test (nicht committen) gegen `IMessageStore` kompilieren: `store.Admin.AllIncomingAsync()` (existiert, siehe `DeliveryCommands`) und `store.Inbox.DeleteIncomingEnvelopesAsync(IReadOnlyList<Envelope>)`. Fehlt Letzteres: **anhalten und fragen** (Ausweichen auf „beim Zustellen verwerfen“ ändert Scenario „Konto wird gelöscht“).
- [ ] **Step 3:** `dotnet ef --version` ergibt 11.x (vorhanden: 11.0.1). Ausgangslage messen: `dotnet test --solution App.slnx` (Zahlen notieren: Domain 101, Application 162, Api 129, Infrastructure 57, Specs 114, E2E 37) und die Betriebstests in `scripts/verify.sh` (133).
- [ ] **Step 4:** `dotnet test --project Tests/Domain.Tests -- --treenode-filter "/*/*/SpecCoverageTests/*"` ist **rot** (43 neue Scenarios ohne Test). Das ist der Maßstab.

### Task 1: Domain und Schema

**Files:**
- Create: `src/Domain/Accounts/AccountDeletion.cs`, `Tests/Domain.Tests/AccountDeletionTests.cs`
- Modify: `src/Infrastructure/Identity/{ApplicationUser,AppDbContext}.cs`; neue Migration

**Interfaces:**
- Produces: `AccountDeletion.Period` (14 Tage), `OverdueAfter` (1 h), `DueAt(requestedAt)`, `IsDue`, `IsOverdue`, `Decide(alreadyRequested, isActiveAdministrator, otherActiveAdministrator)` → `DeletionRequestDecision { Apply, AlreadyRequested, LastAdministrator }`, `BlocksDeletion(isAdministrator, otherActiveAdministrator)`.

- [ ] **Step 1: Test schreiben (rot)** – `Tests/Domain.Tests/AccountDeletionTests.cs`:

```csharp
using App.Domain.Accounts;

namespace App.Domain.Tests;

public class AccountDeletionTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 17, 12, 0, 0, TimeSpan.Zero);

    [Test]
    public async Task Period_IsFourteenDays_AndCannotBeShortened() =>
        await Assert.That(AccountDeletion.DueAt(Now)).IsEqualTo(Now.AddDays(14));

    [Test]
    public async Task IsDue_FromTheDueInstant()
    {
        var due = AccountDeletion.DueAt(Now);
        await Assert.That(AccountDeletion.IsDue(due, due.AddTicks(-1))).IsFalse();
        await Assert.That(AccountDeletion.IsDue(due, due)).IsTrue();
    }

    [Test]
    public async Task IsOverdue_OnlyAfterOneHour()
    {
        var due = AccountDeletion.DueAt(Now);
        await Assert.That(AccountDeletion.IsOverdue(due, due.AddMinutes(60))).IsFalse();
        await Assert.That(AccountDeletion.IsOverdue(due, due.AddMinutes(61))).IsTrue();
    }

    [Test]
    [Arguments(false, false, false, DeletionRequestDecision.Apply)]
    [Arguments(false, true, true, DeletionRequestDecision.Apply)]
    [Arguments(false, true, false, DeletionRequestDecision.LastAdministrator)]
    [Arguments(true, true, false, DeletionRequestDecision.AlreadyRequested)]
    [Arguments(true, false, false, DeletionRequestDecision.AlreadyRequested)]
    public async Task Decide(bool already, bool admin, bool other, DeletionRequestDecision expected) =>
        await Assert.That(AccountDeletion.Decide(already, admin, other)).IsEqualTo(expected);

    [Test]
    public async Task BlocksDeletion_OnlyForTheLastAdministrator()
    {
        await Assert.That(AccountDeletion.BlocksDeletion(true, false)).IsTrue();
        await Assert.That(AccountDeletion.BlocksDeletion(true, true)).IsFalse();
        await Assert.That(AccountDeletion.BlocksDeletion(false, false)).IsFalse();
    }
}
```

- [ ] **Step 2:** `dotnet test --project Tests/Domain.Tests -- --treenode-filter "/*/*/AccountDeletionTests/*"` → Build-Fehler (rot).
- [ ] **Step 3: Implementieren** – `src/Domain/Accounts/AccountDeletion.cs`:

```csharp
namespace App.Domain.Accounts;

public enum DeletionRequestDecision { Apply, AlreadyRequested, LastAdministrator }

/// <summary>Löschfrist eines Kontos. Die Frist ist bewusst nicht konfigurierbar.</summary>
public static class AccountDeletion
{
    public static readonly TimeSpan Period = TimeSpan.FromDays(14);
    public static readonly TimeSpan OverdueAfter = TimeSpan.FromHours(1);

    public static DateTimeOffset DueAt(DateTimeOffset requestedAt) => requestedAt + Period;

    public static bool IsDue(DateTimeOffset dueAt, DateTimeOffset now) => now >= dueAt;

    public static bool IsOverdue(DateTimeOffset dueAt, DateTimeOffset now) => now - dueAt > OverdueAfter;

    public static DeletionRequestDecision Decide(bool alreadyRequested, bool isActiveAdministrator,
        bool otherActiveAdministrator) =>
        alreadyRequested ? DeletionRequestDecision.AlreadyRequested
        : BlocksDeletion(isActiveAdministrator, otherActiveAdministrator) ? DeletionRequestDecision.LastAdministrator
        : DeletionRequestDecision.Apply;

    /// <summary>Ohne anderen aktiven Administrator darf ein Administrator nicht verschwinden.</summary>
    public static bool BlocksDeletion(bool isAdministrator, bool otherActiveAdministrator) =>
        isAdministrator && !otherActiveAdministrator;
}
```

- [ ] **Step 4:** Test grün.
- [ ] **Step 5: Schema.** `ApplicationUser` ergänzen:

```csharp
    /// <summary>Löschfrist: beantragt, fällig und Kennung der Löschung (für den Widerruf). Alle drei oder keines.</summary>
    public DateTimeOffset? DeletionRequestedAt { get; set; }
    public DateTimeOffset? DeletionDueAt { get; set; }
    public Guid? DeletionId { get; set; }
```
  `MessageHistoryEntry` (neu, `src/Infrastructure/Identity/MessageHistoryEntry.cs`): `long Id`, `string AccountId`, `int Kind`, `DateTimeOffset At`. In `AppDbContext`: `DbSet<MessageHistoryEntry> MessageHistory`; in `OnModelCreating`: `ToTable("MessageHistory")`, Index auf `AccountId`, **kein** Fremdschlüssel (Löschen geschieht ausdrücklich in der Transaktion; so bleibt ein Fehler dort sichtbar), Index auf `ApplicationUser.DeletionDueAt` (Filter `IS NOT NULL`).
- [ ] **Step 6: Migration:** `ASPNETCORE_ENVIRONMENT=Development dotnet ef migrations add AddAccountDeletion --project src/Infrastructure --startup-project src/Api --output-dir Migrations`. Prüfen: **nur** drei Spalten, Tabelle `MessageHistory` und zwei Indizes; sonst anhalten.
- [ ] **Step 7:** `dotnet build App.slnx` → Commit nach grünem Lauf: `git add -A src Tests && git commit -m "feat(auth): add account deletion rules and schema"`.

### Task 2: Nachrichten, Antrag und Widerruf (Application)

**Files:**
- Create: `src/Application/Abstractions/IAccountDeletionStore.cs`, `Features/Account/RequestAccountDeletion.cs`, `Features/Account/CancelAccountDeletion.cs`, `Tests/Application.Tests/AccountDeletionTests.cs`
- Modify: `IAccountDirectory.cs` (`AccountRef`), `IAdministrationStore.cs`, `Features/Mail/{AccountMail,AccountMailHandler,MailTexts}.cs`, `Features/Session/SignInWithPassword.cs`, `Tests/Application.Tests/{Fakes,FakeAdministration}.cs`

**Interfaces:**
- Produces:
  - `AccountRef` bekommt **am Ende** `DateTimeOffset? DeletionDueAt = null`; `bool DeletionPending => DeletionDueAt is not null`.
  - `AccountMail` bekommt **am Ende** `DateTimeOffset? DueAt = null`; `AccountMailKind` am Ende: `DeletionRequested` (17), `DeletionCancelled` (18), `AccountDeleted` (19).
  - `IAdministrationStore.OtherActiveAdministratorExistsAsync(string excludingAccountId)`.
  - `public record DeletionRequest(Guid Id, DateTimeOffset RequestedAt, DateTimeOffset DueAt);`
  - `IAccountDeletionStore`: `Task<DeletionRequest?> CurrentAsync(string accountId)`; `Task<DeletionRequest> BeginAsync(string accountId, DateTimeOffset now)` (setzt Spalten **und neuen Security Stamp**, gehört in die `ExclusiveAsync`-Transaktion); `Task<bool> CancelAsync(string accountId, Guid deletionId)` (löscht die drei Spalten nur bei passender Kennung, **ändert den Stamp nicht**); `string CreateCancelToken(string accountId, DeletionRequest request)`; `Guid? ReadCancelToken(string accountId, string token)` (prüft Ablauf, Inhalt und Konto).
  - `RequestAccountDeletion(string AccountId)` → `RequestAccountDeletionStatus { Requested, LastAdministrator, NotFound }`.
  - `CancelAccountDeletion(string? AccountId, string? Token, string? Password)` → `CancelAccountDeletionStatus { Cancelled, InvalidLink, WrongPassword }`.

- [ ] **Step 1: Tests schreiben (rot)** – `Tests/Application.Tests/AccountDeletionTests.cs`. Mit den vorhandenen Fakes (`FakeAccounts`, `RecordingOutbox`, `FakeAdministration`) und einem `FakeDeletions : IAccountDeletionStore` (Wörterbuch Konto → `DeletionRequest`; `CreateCancelToken` liefert `$"{accountId}|{id}"`, `ReadCancelToken` das Gegenstück). Tests:
  1. `Request_QueuesDeletionRequestedMail_WithDueDate`: Konto A, Antrag → `FakeDeletions.CurrentAsync("a")` gesetzt, Mail `DeletionRequested` mit `DueAt == Now.AddDays(14)` und der Sprache des Kontos; Status `Requested`.
  2. `SecondRequest_KeepsFirstDueDate`: zweiter Antrag zu späterer Zeit → `DueAt` unverändert, keine zweite Mail.
  3. `LastAdministrator_IsRefused`: einziger Administrator → `LastAdministrator`, nichts gesetzt, keine Mail.
  4. `AnotherAdministrator_AllowsTheRequest`: zwei Administratoren → `Requested`.
  5. `PendingAdministrator_DoesNotCount`: Administrator A in der Frist (`FakeAdministration.MarkPending("a")`), B beantragt → `LastAdministrator`.
  6. `Cancel_WithLinkAndPassword`: Konto in der Frist, richtiges Passwort → `Cancelled`, Spalten leer, Mail `DeletionCancelled`.
  7. `Cancel_WrongPassword_KeepsTheRequest_AndCountsFailures`: `WrongPassword`, `fake.Failures("a") == 1`, Antrag bleibt.
  8. `Cancel_Link_UsedTwice_IsRejected`: zweiter Aufruf → `InvalidLink`.
  9. `Cancel_ForeignOrBrokenToken_IsRejected`: Token mit fremder Konto-Kennung und `"kaputt"` → `InvalidLink`; Konto ohne Antrag → `InvalidLink` (kein Hinweis, ob je ein Konto existierte).
  10. `SignIn_InDeletionPeriod_IsDenied_LikeAWrongPassword`: richtiges Passwort, Konto in der Frist → `SignInDenied`; Ergebnis **gleich** dem bei gesperrtem Konto (derselbe Typ, kein Zusatz).
  11. `Mail_DeletionRequested_LinkIsBuiltAtDelivery_NotStored`: `AccountMailHandler.Handle` mit `DeletionRequested` ruft `CreateCancelToken` erst dort auf, `mail` selbst enthält weder Token noch Link (`JsonSerializer.Serialize(mail)` enthält `"/cancel-deletion"` nicht und kein `token`) → deckt „Link steht nicht in gespeicherten Nachrichten“. Ist der Antrag inzwischen widerrufen, wird nichts gesendet (Anlass entfallen).
  12. `Mail_Texts`: DE/EN-Betreff und Text nennen Datum (`yyyy-MM-dd`), Widerruf und – für `DeletionRequested` – den Link.
  13. `StoredKinds_KeepTheirNumbers`: 16, 17, 18, 19.
  14. `Messages_DoNotLeakSecrets`: `ToString()` von `RequestAccountDeletion` und `CancelAccountDeletion` nennt nur den Typnamen (siehe `MessageLoggingTests`, das alle automatisch erfasst; Lauf prüfen).
- [ ] **Step 2:** Lauf: `dotnet test --project Tests/Application.Tests -- --treenode-filter "/*/*/AccountDeletionTests/*"` → rot (Build-Fehler).
- [ ] **Step 3: Implementieren.** `RequestAccountDeletion.cs`:

```csharp
using App.Application.Abstractions;
using App.Application.Features.Mail;
using App.Domain.Accounts;

namespace App.Application.Features.Account;

public record RequestAccountDeletion(string AccountId)
{
    public override string ToString() => nameof(RequestAccountDeletion); // keine Kennungen in Logs
}

public enum RequestAccountDeletionStatus { Requested, LastAdministrator, NotFound }

public static class RequestAccountDeletionHandler
{
    public static async Task<RequestAccountDeletionStatus> Handle(RequestAccountDeletion command,
        IAccountDirectory accounts, IAdministrationStore administration, IAccountDeletionStore deletions,
        IMailOutbox outbox, TimeProvider time)
    {
        var id = command.AccountId;
        // Alles in der Sperre der Verwaltung: Zwei gleichzeitige Anträge zweier Administratoren sehen einander.
        var (status, request) = await administration.ExclusiveAsync(id, async () =>
        {
            if (await accounts.FindByIdAsync(id) is null) return (RequestAccountDeletionStatus.NotFound, (DeletionRequest?)null);
            var current = await deletions.CurrentAsync(id);
            var decision = AccountDeletion.Decide(current is not null, await administration.IsActiveAdministratorAsync(id),
                await administration.OtherActiveAdministratorExistsAsync(id));
            return decision switch
            {
                DeletionRequestDecision.LastAdministrator => (RequestAccountDeletionStatus.LastAdministrator, null),
                DeletionRequestDecision.AlreadyRequested => (RequestAccountDeletionStatus.Requested, null),
                _ => (RequestAccountDeletionStatus.Requested, await deletions.BeginAsync(id, time.GetUtcNow())),
            };
        });
        // Erst nach der Transaktion: Ein zurückgerollter Antrag darf nicht angekündigt werden.
        if (request is not null && await accounts.FindByIdAsync(id) is { } account)
            await outbox.QueueAsync(new(AccountMailKind.DeletionRequested, account.Email, account.Language.Code,
                account.Id, DueAt: request.DueAt));
        return status;
    }
}
```
  `CancelAccountDeletion.cs`: wie `ConfirmEmailHandler` (`AccountIdInput.IsPlausible`, Token nicht leer, `FindByIdAsync` mit `DeletionPending`, `deletions.ReadCancelToken` und Abgleich mit `CurrentAsync(...).Id`, sonst `InvalidLink`; Passwort 1–128 Zeichen, `PasswordGate.PassesAsync` sonst `WrongPassword`; dann `administration.ExclusiveAsync(id, () => deletions.CancelAsync(id, deletionId))`; bei `true` Mail `DeletionCancelled`, sonst `InvalidLink`). `ToString()` überschreiben.
  `SignInWithPassword`: Bedingung `is not { Blocked: false, Confirmed: true, DeletionPending: false }` (gleicher Rückgabewert `SignInDenied`). `AccountMailHandler.LinkAsync`: neuer Zweig für `DeletionRequested` → Konto laden, `deletions.CurrentAsync`, bei `null` Anlass entfallen (`return null`), sonst Pfad `/cancel-deletion` mit `accountId` und `deletions.CreateCancelToken(...)`; `Handle` erhält den Parameter `IAccountDeletionStore`. `MailTexts.Render`: `DeletionRequested` (mit `{link}` und Datum aus `mail.DueAt`), `DeletionCancelled`, `AccountDeleted` (kein Link, keine Kontodaten), je DE/EN.
- [ ] **Step 4:** Fakes/`FakeAdministration` anpassen (`OtherActiveAdministratorExistsAsync`, `MarkPending`), Tests grün, ganzes `Application.Tests` grün.
- [ ] **Step 5: Commit** nach grünem Lauf: `feat(auth): request and cancel account deletion`.

### Task 3: Umsetzung in der Infrastruktur und Endpoints (BDD)

**Files:**
- Create: `src/Infrastructure/Identity/AccountDeletionStore.cs`, `src/Api/Security/StrongWhenFactorsFilter.cs`, `src/Api/Endpoints/AccountEndpoints.cs`, `Tests/Specs/Features/KontoLoeschen.feature`, `Tests/Specs/Steps/AccountDeletionSteps.cs`, `Tests/Api.Tests/AccountEndpointTests.cs`
- Modify: `AdministrationStore.cs`, `AccountDirectory.cs` (`ToRef` mit `DeletionDueAt`), `SessionService.cs`, `AccountSignInManager.cs`, `DependencyInjection.cs`, `Program.cs`, `Api.Tests/{OpenApiTests,SecureByDefaultTests}.cs`

**Interfaces:**
- Consumes: Task 2.
- Produces: `POST /api/account/deletion` (204; 403 `auth.reauthentication_required` oder `admin.weak_sign_in`; 409 `deletion.last_administrator`; 429), `POST /api/account/deletion/cancel` (anonym; Body `{accountId, token, password}`; 204; 400 `token.invalid` / `password.wrong`; 429).

- [ ] **Step 1: `.feature` schreiben (rot).** `KontoLoeschen.feature` mit den 23 Scenarios der Zeilen „beantragen“ (acht), „widerrufen“ (fünf), „durchführen“ (sechs: Konto wird gelöscht, Abschlussnachricht, Admin-Protokoll bleibt, Adresse wieder frei, Nachholen nach Ausfall, Noch nicht fälliges Konto bleibt) und „Letzter Administrator“ (vier). „Löschen scheitert“ und „Log enthält keine Adresse“ stehen in A. Titel **wörtlich** aus der Spec, Texte fachlich; Steps in `AccountDeletionSteps.cs` nach dem Muster `SignOutEverywhereSteps` (`ApiClient`, `AccountFixture`, `Mailbox`). Besonderheiten:
  - **Fälligkeit** setzen: `UPDATE "AspNetUsers" SET "DeletionDueAt" = now() - interval '1 minute' WHERE "Email" = @e` über `new Npgsql.NpgsqlConnection(await app.GetConnectionStringAsync("appdb"))` (Muster `AdminFixture`).
  - **Gleichzeitig:** Beide Anträge starten, während die Zeile eines Administrators in einer eigenen Verbindung gesperrt ist (`SELECT … FOR UPDATE`), dann freigeben (siehe `ParallelSignInSteps`); Erwartung: genau einmal 204, einmal 409.
  - **Kollege weg:** Rolle des zweiten Administrators per SQL aus `AspNetUserRoles` entfernen, Fälligkeit setzen, Dienstlauf abwarten; Erwartung: Konto vorhanden, nicht anmeldbar.
  - **Nachholen nach Ausfall:** Fälligkeit setzen, solange der Dienst noch nicht lief (`Deletion:Interval`-Wartezeit abwarten) – das Scenario beweist nur „wird später gelöscht“, Neustart-Variante liegt im Deployment-Test (Task 7).
  - **Anmelden in der Löschfrist:** Passwort- und Passkey-Anmeldung (`SoftwareAuthenticator`), Antwort **byte-gleich** zu der bei falschem Passwort (Status, `code`).
- [ ] **Step 2:** `dotnet test --project Tests/Specs -- --treenode-filter "/*/*/KontoLoeschen*/*"` → rot.
- [ ] **Step 3: `AccountDeletionStore`** (Infrastruktur), mit `UserManager<ApplicationUser>`, `AppDbContext`, `IDataProtectionProvider`:

```csharp
public sealed class AccountDeletionStore(UserManager<ApplicationUser> users, AppDbContext database,
    IDataProtectionProvider protection) : IAccountDeletionStore
{
    private ITimeLimitedDataProtector Protector => protection.CreateProtector("App.AccountDeletion.Cancel").ToTimeLimitedDataProtector();

    public async Task<DeletionRequest?> CurrentAsync(string accountId) =>
        await database.Users.AsNoTracking().Where(u => u.Id == accountId && u.DeletionDueAt != null)
            .Select(u => new DeletionRequest(u.DeletionId!.Value, u.DeletionRequestedAt!.Value, u.DeletionDueAt!.Value))
            .SingleOrDefaultAsync();

    public async Task<DeletionRequest> BeginAsync(string accountId, DateTimeOffset now)
    {
        var user = await users.FindByIdAsync(accountId) ?? throw new InvalidOperationException("Konto nicht gefunden.");
        var request = new DeletionRequest(Guid.NewGuid(), now, AccountDeletion.DueAt(now));
        (user.DeletionId, user.DeletionRequestedAt, user.DeletionDueAt) = (request.Id, request.RequestedAt, request.DueAt);
        // Neuer Stamp: beendet alle Sitzungen und offenen zweiten Faktoren und speichert die Spalten mit.
        var result = await users.UpdateSecurityStampAsync(user);
        if (!result.Succeeded) throw new InvalidOperationException("Löschfrist konnte nicht gespeichert werden.");
        return request;
    }

    public async Task<bool> CancelAsync(string accountId, Guid deletionId)
    {
        // Eine Anweisung, bedingt auf die Kennung: Ein zweiter, gleichzeitiger Widerruf findet nichts mehr vor.
        var changed = await database.Users.Where(u => u.Id == accountId && u.DeletionId == deletionId)
            .ExecuteUpdateAsync(s => s.SetProperty(u => u.DeletionId, (Guid?)null)
                .SetProperty(u => u.DeletionRequestedAt, (DateTimeOffset?)null)
                .SetProperty(u => u.DeletionDueAt, (DateTimeOffset?)null));
        return changed == 1;
    }

    public string CreateCancelToken(string accountId, DeletionRequest request) =>
        UrlToken.Encode(Protector.Protect($"{accountId}|{request.Id:N}", request.DueAt));

    public Guid? ReadCancelToken(string accountId, string token)
    {
        if (!UrlToken.TryDecode(token, out var decoded)) return null;
        try
        {
            var parts = Protector.Unprotect(decoded).Split('|');
            return parts is [var account, var id] && account == accountId && Guid.TryParseExact(id, "N", out var parsed)
                ? parsed : null;
        }
        catch (CryptographicException) { return null; } // verändert oder abgelaufen
    }
}
```
  Hinweis: `ExecuteUpdateAsync` umgeht den Change Tracker; danach `database.ChangeTracker.Clear()` bzw. das Konto neu laden, wenn es im selben Scope gelesen wurde.
- [ ] **Step 4: Weitere Stellen.** `AdministrationStore.IsActiveAdministratorAsync` und `OtherActiveAdministratorExistsAsync` (`administrators` ohne das Konto, `EmailConfirmed`, `BlockedAt == null`, `DeletionDueAt == null`); `SessionService.StartAsync` weist `DeletionDueAt is not null` ab; `AccountSignInManager.ValidateSecurityStampAsync` akzeptiert nur `BlockedAt: null, DeletionDueAt: null`; `AccountDirectory.ToRef` setzt `DeletionDueAt`; DI: `AddScoped<IAccountDeletionStore, AccountDeletionStore>()`; `Program.cs`: `AlwaysUseServiceLocationFor<IAccountDeletionStore>()`.
- [ ] **Step 5: Filter und Endpoints.** `StrongWhenFactorsFilter`: wie `AdminFactorProtectionFilter`, aber `RequiresStrongSignIn` ohne Rollenbedingung (neue Domänenmethode `FactorProtection.RequiresStrongSignInForSensitiveData(hasPasskey, hasTwoFactor) => hasPasskey || hasTwoFactor` mit Test in `Tests/Domain.Tests`). `AccountEndpoints.MapAccount()`:

```csharp
var account = app.MapGroup("/api/account").RequireRateLimiting(AuthRateLimit.Policy);
account.MapPost("/deletion", async (ClaimsPrincipal user, ISessionService session, IMessageBus bus, CancellationToken ct) =>
{
    var status = await bus.InvokeAsync<RequestAccountDeletionStatus>(new RequestAccountDeletion(user.AccountId()), ct);
    if (status == RequestAccountDeletionStatus.LastAdministrator)
        return Results.Problem(statusCode: 409, extensions: new Dictionary<string, object?> { ["code"] = "deletion.last_administrator" });
    await session.EndAsync(); // auch die aktuelle Sitzung, sofort
    return Results.NoContent();
}).AddEndpointFilter<RecentAuthenticationFilter>().AddEndpointFilter<StrongWhenFactorsFilter>()
  .WithSummary("Konto löschen beantragen").Produces(204).ProducesProblem(403).ProducesProblem(409).ProducesProblem(429);

account.MapPost("/deletion/cancel", async (CancelAccountDeletion command, IMessageBus bus, CancellationToken ct) =>
    await bus.InvokeAsync<CancelAccountDeletionStatus>(command, ct) switch
    {
        CancelAccountDeletionStatus.Cancelled => Results.NoContent(),
        CancelAccountDeletionStatus.InvalidLink => Results.ValidationProblem(new Dictionary<string, string[]> { ["errors"] = ["token.invalid"] }),
        _ => Results.ValidationProblem(new Dictionary<string, string[]> { ["errors"] = ["password.wrong"] }),
    }).AllowAnonymous().WithSummary("Löschung widerrufen").Produces(204).ProducesProblem(400).ProducesProblem(429);
```
  Der Widerruf-Endpoint folgt exakt dem Fehlerformat von `/confirm-email` (siehe `RegistrationEndpoints`); beim Umsetzen dessen `Errors(...)`-Hilfe wiederverwenden. In `Program.cs`: `app.MapAccount();`. Inventartests (`OpenApiTests`, `SecureByDefaultTests`) um die beiden Endpoints ergänzen (gewollte Hürde).
- [ ] **Step 6:** Specs-Lauf des Features grün; `Api.Tests` grün (u. a. `RevokedSessionTests`: nach dem Antrag ist die Sitzung beendet).
- [ ] **Step 7: Commit:** `feat(auth): account deletion endpoints and storage`.

### Task 4: Löschung durchführen

**Files:**
- Create: `src/Application/Abstractions/IPendingMail.cs`, `src/Application/Features/Account/ProcessDueDeletions.cs`, `src/Api/Delivery/WolverinePendingMail.cs`, `src/Api/AccountDeletionService.cs`, `Tests/Application.Tests/DeletionProcessingTests.cs`
- Modify: `IAccountDeletionStore.cs`, `AccountDeletionStore.cs`, `DependencyInjection.cs`/`Program.cs`, `appsettings.json`

**Interfaces:**
- `IAccountDeletionStore` bekommt `Task<IReadOnlyList<DueDeletion>> DueAsync(DateTimeOffset now)` (`record DueDeletion(string AccountId, string Email, string LanguageCode, bool IsAdministrator)`), `Task DeleteAsync(string accountId)` (alles in **einer** Transaktion) und `Task<DeletionReport> ReportAsync(DateTimeOffset now)` (`record DeletionReport(int Pending, IReadOnlyList<TimeSpan> Overdue)`).
- `IPendingMail.DiscardForAsync(string email)`: entfernt alle noch nicht zugestellten Nachrichten an die Adresse, liefert die Anzahl.
- `ProcessDueDeletions` → `int` (gelöscht); `ProcessDueDeletionsHandler.Handle(command, IAccountDeletionStore, IAdministrationStore, IPendingMail, IMailOutbox, ILogger<…>, TimeProvider)`.

- [ ] **Step 1: Tests (rot)** – `DeletionProcessingTests.cs` mit Fakes: (a) fälliges Konto → `DeleteAsync` aufgerufen, danach **eine** Nachricht `AccountDeleted` an die bisherige Adresse und Sprache, ohne `AccountId`, ohne Link; (b) `DiscardForAsync` kommt **vor** `DeleteAsync` (Reihenfolge im Fake notieren); (c) `DeleteAsync` wirft → Konto bleibt, keine Abschlussnachricht, nächster Lauf versucht es erneut (zweiter Aufruf löscht); (d) nicht fälliges Konto: nichts; (e) einziger Administrator (kein anderer aktiver): nicht gelöscht, nicht angemeldet, im Report als überfällig; (f) **Log enthält keine Adresse:** `ILogger`-Fake sammelt Texte, kein Eintrag enthält `@`; ein Eintrag enthält die Kennung; (g) Nachrichten, die schon verschickt sind, bleiben unberührt (kein Zugriff über `IPendingMail` nach der Löschung). **„Löschen scheitert“** und **„Log enthält keine Adresse“** sind damit abgedeckt → Zeilen in `Tests/spec-coverage.md`.
- [ ] **Step 2:** rot.
- [ ] **Step 3: Handler:**

```csharp
public static class ProcessDueDeletionsHandler
{
    public static async Task<int> Handle(ProcessDueDeletions command, IAccountDeletionStore deletions,
        IAdministrationStore administration, IPendingMail pending, IMailOutbox outbox,
        ILogger<ProcessDueDeletions> logger, TimeProvider time)
    {
        var done = 0;
        foreach (var due in await deletions.DueAsync(time.GetUtcNow()))
        {
            try
            {
                var deleted = await administration.ExclusiveAsync(due.AccountId, async () =>
                {
                    // Die Prüfung gilt für den Stand in der Sperre, nicht für den vom Abruf.
                    if (AccountDeletion.BlocksDeletion(due.IsAdministrator,
                            await administration.OtherActiveAdministratorExistsAsync(due.AccountId)))
                        return false;
                    await pending.DiscardForAsync(due.Email);
                    await deletions.DeleteAsync(due.AccountId);
                    return true;
                });
                if (!deleted) { logger.LogError("Löschung nicht möglich: letzter Administrator {AccountId}.", due.AccountId); continue; }
                logger.LogInformation("Konto gelöscht: {AccountId}.", due.AccountId);
                await outbox.QueueAsync(new(AccountMailKind.AccountDeleted, due.Email, due.LanguageCode));
                done++;
            }
            // Ein Konto darf die übrigen nicht aufhalten; der nächste Lauf versucht es erneut.
            catch (Exception e) when (e is not OperationCanceledException)
            {
                logger.LogError(e, "Löschung gescheitert: {AccountId}.", due.AccountId);
            }
        }
        return done;
    }
}
```
  Achtung beim Umsetzen: `logger.LogError(e, …)` darf die Adresse nicht über die Ausnahme ins Log bringen (EF/Npgsql-Fehler können Werte nennen; `log_error_verbosity=terse` ist gesetzt). Kommt dennoch eine Adresse vor, nur `e.GetType().Name` loggen.
- [ ] **Step 4: `DeleteAsync`** (Infrastruktur), in `database.Database.BeginTransactionAsync()` (liegt bereits in der äußeren `ExclusiveAsync`-Transaktion; **keine** zweite öffnen – `Database.CurrentTransaction` prüfen):

```csharp
await database.MessageHistory.Where(h => h.AccountId == accountId).ExecuteDeleteAsync();
await database.UsedAuthenticatorCodes.Where(c => c.AccountId == accountId).ExecuteDeleteAsync();
var user = await users.FindByIdAsync(accountId) ?? throw new InvalidOperationException("Konto nicht gefunden.");
var result = await users.DeleteAsync(user); // Identity-Tabellen (Rollen, Passkeys, Tokens, Logins) fallen über ihre Fremdschlüssel mit
if (!result.Succeeded) throw new InvalidOperationException("Konto konnte nicht gelöscht werden.");
```
  **Admin-Protokoll bleibt:** `AdminAudit` hat keinen Fremdschlüssel und die API darf dort ohnehin nicht löschen. Prüfen, dass `AspNetUserPasskeys`/`AspNetUserClaims`/`AspNetUserLogins`/`AspNetUserTokens`/`AspNetUserRoles` per `ON DELETE CASCADE` hängen (Migration `…Identity…`); fehlt eines, ausdrücklich löschen.
- [ ] **Step 5: `WolverinePendingMail`:** über `IMessageStore` (wie in `DeliveryCommands`) `AllIncomingAsync()`, `Read(e.Data!)` auf `AccountMail`, Filter `string.Equals(m.To, email, OrdinalIgnoreCase)`, `store.Inbox.DeleteIncomingEnvelopesAsync(envelopes)`; Dead Letters derselben Adresse über `store.DeadLetters.DiscardAsync(query)` (Query wie in `Failed(...)`, danach Filter). Die in Task 0 geprüften Methodennamen verwenden.
- [ ] **Step 6: Dienst.** `AccountDeletionService : BackgroundService` im Api (nach `UnknownSignInCleanup`, `IMessageBus.InvokeAsync(new ProcessDueDeletions())`; erster Lauf nach `min(1 Minute, Deletion:Interval)`, dann alle `Deletion:Interval` (Standard 1 h; `<= 0` oder `> 1 h` → `InvalidOperationException` beim Start); Fehler loggen, nie beenden). Registrierung nur bei Datenbank (`hasDatabase`). `appsettings.json`: kein Eintrag (Standard). `Tests/Specs/Support/AppUnderTest.cs`: `Deletion:Interval=00:00:01` (damit läuft der Dienst im Specs-Lauf jede Sekunde, auch der erste Lauf).
- [ ] **Step 7:** Tests grün; Features „Konto wird gelöscht“, „Abschlussnachricht“, „Admin-Protokoll bleibt“, „Adresse wieder frei“, „Nachholen nach Ausfall“, „Noch nicht fälliges Konto bleibt“, „Der andere Administrator ist inzwischen weg“ grün.
- [ ] **Step 8: Commit:** `feat(auth): delete due accounts`.

### Task 5: Nachrichtenverlauf

**Files:**
- Create: `src/Application/Abstractions/IMessageHistory.cs`, `src/Infrastructure/Identity/MessageHistory.cs`, `Tests/Application.Tests/MessageHistoryTests.cs`
- Modify: `AccountMailHandler.cs`, `DependencyInjection.cs`

**Interfaces:** `IMessageHistory.RecordAsync(string accountId, AccountMailKind kind)`; Der Zeitpunkt kommt vom Dienst (`TimeProvider`).

- [ ] **Step 1: Tests (rot):** (a) nach erfolgreichem `Send` genau ein Eintrag mit Art und Konto; (b) Konto per `mail.AccountId`, sonst über `FindByEmailAsync(mail.To)`; unbekannte Adresse → kein Eintrag, kein Fehler; (c) **Vermerken scheitert** (`IMessageHistory` wirft): `Handle` wirft **nicht**, die Nachricht gilt als zugestellt (kein `DeliveryDeferredException`), `ILogger` erhält einen Eintrag **ohne** Adresse; (d) **kein Eintrag, wenn der Versand scheitert**; (e) `AccountDeleted` erzeugt keinen Eintrag (Konto weg).
- [ ] **Step 2:** rot. **Step 3:** `AccountMailHandler.Handle` bekommt `IMessageHistory history, ILogger<AccountMail> logger`; nach `await sender.SendAsync(...)`: `try { await RecordAsync(...) } catch (Exception e) when (e is not OperationCanceledException) { logger.LogError("Verlauf nicht vermerkt ({Type}).", e.GetType().Name); }` – **außerhalb** des `try`, der Versandfehler in Wiederholungen übersetzt, damit ein Fehler hier nie erneut sendet. `MessageHistory`-Implementierung: `database.MessageHistory.Add(new() { AccountId, Kind = (int)kind, At = time.GetUtcNow() }); await database.SaveChangesAsync();`.
- [ ] **Step 4:** grün; Spec „Zugestellte Nachricht bleibt weiterhin nicht gespeichert“ per Specs/Deployment-Bestandstest (`DeliveryTests`) weiter grün – nichts an der Löschlogik der Zustellung ändern. **Step 5: Commit:** `feat(delivery): keep a message history per account`.

### Task 6: Datenexport

**Files:**
- Create: `src/Application/Abstractions/IAccountExport.cs`, `src/Application/Features/Account/ExportAccount.cs`, `src/Infrastructure/Identity/AccountExport.cs`, `Tests/Application.Tests/AccountExportTests.cs`
- Modify: `AccountEndpoints.cs`, `OpenApiTests`/`SecureByDefaultTests`

**Interfaces:**
- `ExportAccount(string AccountId)` → `AccountExportDocument?` mit `ExportedAt`, `Account` (`Email`, `DisplayName`, `Language`, `Theme`, `ColorTheme`, `EmailConfirmed`, `Roles`, `Blocked`, `TwoFactorEnabled`), `Passkeys` (`Name`, `CreatedAt`), `AdminLog` (`Action`, `At`, `Role` = `"target"`/`"actor"`), `Messages` (`Kind` als Name, `At`). **Keine** Felder für Hash, Schlüssel, Codes, Stempel, Fremdkennungen.
- `GET /api/account/export` → 200 `application/json`, `Content-Disposition: attachment; filename="account-export.json"`, `Cache-Control: no-store`.

- [ ] **Step 1: Tests (rot):** (a) Handler liefert für ein Konto mit allem die erwarteten Abschnitte; (b) **Reflexionstest „keine Geheimnisse“:** `JsonSerializer.Serialize(document)` enthält keinen der Eigenschaftsnamen `PasswordHash`, `SecurityStamp`, `ConcurrencyStamp`, `AuthenticatorKey`, `RecoveryCode`, `PublicKey`, `ActorId`, `TargetId` und keine Kennung eines zweiten Kontos; (c) `ToString()` nur Typname. Specs-Scenarios (F): „Eigene Daten herunterladen“, „Export enthält keine Geheimnisse“ (Konto mit Passwort, 2FA, Wiederherstellungscodes, Passkey; Antworttext durchsuchen nach Hash-Präfix `AQAAAA`, Schlüssel, Codes), „Export ohne frische Anmeldung“ (Sitzung per SQL-Vorgriff alt machen: `RecentAuthenticationTests` zeigt das Muster), „Export ohne Anmeldung“, „Fremde Daten“, „Antwort wird nicht zwischengespeichert“; P: „Zu viele Exporte“ (Muster `RateLimitPartitionTests`).
- [ ] **Step 2:** rot. **Step 3:** `AccountExport` liest **ausschließlich per Projektion** (`AsNoTracking().Select(...)`, nie die Entity: wie `AdministrationStore.FindAsync`); Passkeys aus `database.Set<IdentityUserPasskey<string>>()` (`Name`, `CreatedAt`), Protokoll `database.AdminAudit.Where(e => e.TargetId == id || e.ActorId == id)`, Verlauf `database.MessageHistory`. Endpoint mit `RequireRateLimiting(AuthRateLimit.Policy)`, `RecentAuthenticationFilter`, `StrongWhenFactorsFilter`; Antwort `Results.Json(document, …)` plus Header (`Cache-Control: no-store`, `Content-Disposition`). Inventartests anpassen.
- [ ] **Step 4:** grün. **Step 5: Commit:** `feat(account): export own data`.

### Task 7: Prüfbefehl

**Files:**
- Create: `src/Api/Operations/DeletionCommands.cs`, `Tests/Api.Tests/DeletionCommandTests.cs`, `Tests/Deployment/DeletionCommandStackTests.cs`
- Modify: `Program.cs`, `Tests/Domain.Tests/Repository/OperationsHandbookTests.cs`

**Interfaces:** Befehl `account-deletions-check`: Exit 0 (nichts), 1 (überfällig oder letzter Administrator), 2 (nicht prüfbar). Ausgabe: Anzahl und Alter („Überfällige Löschungen: 2 (ältestes seit 5 h).“), nie Adresse oder Kennung.

- [ ] **Step 1: Tests (rot)** nach dem Muster `SessionCommandTests`/`DeliveryCommandTests`: (a) keine Konten in Frist → 0, (b) laufende Frist → 0, (c) ein Konto seit 2 h fällig → 1, Ausgabe nennt Anzahl und Alter, **keine** Adresse/Kennung (Konto mit erkennbarer Adresse anlegen, Ausgabe durchsuchen), (d) einziger Administrator überfällig → 1, (e) Datenbank unerreichbar (`SimulatedConnection`) → 2 ohne Geheimnisse. D: mit dem Compose-Stack aus `SessionCommandStackTests`: Konto anlegen, Antrag, Fälligkeit per SQL, Befehl im API-Container → Exit 1 mit Anzahl; nach Dienstlauf (`Deletion:Interval` im Test-Compose kurz) Exit 0 und Konto weg; **Neustart-Variante:** API anhalten, Fälligkeit setzen, API starten → Konto wird gelöscht (Scenario „Nachholen nach Ausfall“).
- [ ] **Step 2:** rot. **Step 3:** `DeletionCommands.RunAsync(IConfiguration, TextWriter?, TimeProvider?)` nach dem Muster von `SessionCommands`; Abfrage `IAccountDeletionStore.ReportAsync(now)` (Konten mit `DeletionDueAt` nicht null, überfällig = `AccountDeletion.IsOverdue`). `Program.cs`: Name in die Befehlsliste und `switch`; `OperationsHandbookTests` auf mindestens fünf Befehle-Klassen anpassen, wenn er zählt.
- [ ] **Step 4:** Tests grün (D im Gesamtlauf). **Step 5: Commit:** `feat(ops): check overdue account deletions`.

### Task 8: Oberfläche

**Files:**
- Create: `src/web/src/app/features/profile/account.section.ts`, `src/web/src/app/features/session/cancel-deletion.page.{ts,html}`, `Tests/web/account-deletion.spec.ts`
- Modify: `profile.page.ts`, `app.routes.ts`, `login.page.{ts,html}`, `public/i18n/{de,en}.json`, `styles.scss`, `Tests/web/profile.page.spec.ts` (Abschnittszahl 5 → 6)

- [ ] **Step 1: Tests (rot)** – `Tests/web/account-deletion.spec.ts` (Vitest, Muster `sign-out-everywhere.spec.ts`): (a) Abschnitt „Konto“ mit `data-test` `export` und `delete`; (b) **Export** ruft `GET /api/account/export` und löst den Download aus (Blob-URL, Dateiname `account-export.json`); (c) **Löschen** öffnet erst die Rückfrage, `cancel` sendet **nichts** („Rückfrage zum Löschen abbrechen“), `confirm` sendet `POST /api/account/deletion`, leert `sessions` und führt zu `/login?deletion=requested`; (d) Fehler 403 `auth.reauthentication_required` zeigt den Hinweis auf erneutes Anmelden (vorhandenes Muster der Profilabschnitte), 409 `deletion.last_administrator` zeigt eine eigene Meldung; (e) Widerrufsseite: Felder aus `accountId` und `token` der Adresse, Passwort Pflicht, `POST …/cancel`; Erfolg → Hinweis und Link zur Anmeldung; `token.invalid`/`password.wrong` zeigen jeweils eine **allgemeine** Meldung; (f) die Anmeldeseite zeigt bei `?deletion=requested` einen `role="status"`-Hinweis (`data-test="deletion-requested"`).
- [ ] **Step 2:** `npm run test:web` → rot. **Step 3:** Umsetzung wie `sign-out-everywhere.section.ts` (Standalone, Dialog mit Fokus auf „Abbrechen“, `Escape`, Bezeichnungen mit `aria-describedby`); Löschen räumlich getrennt mit Warnstufe (`theme-danger`), Text nennt 14 Tage, Widerruf und die Nachricht. Alle Texte als Schlüssel `account.*`, `cancelDeletion.*`, `login.deletionRequested` in **beiden** `i18n`-Dateien (`TranslationTests` prüft Gleichheit der Schlüssel). Route `cancel-deletion` ohne Guard.
- [ ] **Step 4:** `npm run test:web` und `npm run build:web` grün. **Ansehen:** Mit Wegwerf-Datenbank (`Persistence__UseVolume=false aspire start --non-interactive`) im eingebauten Browser: Profil → Konto (DE/EN, 375 px), Dialog per Tastatur, Antrag → Anmeldeseite mit Hinweis, Widerrufsseite mit Link aus Mailpit; danach `aspire stop --non-interactive`. Screenreader nicht geprüft – im Ergebnis festhalten.
- [ ] **Step 5: Commit:** `feat(web): account export and deletion`.

### Task 9: Handbuch, ADR und Doku

- [ ] **Step 1:** `docs/betrieb/handbuch.md`: neuer Abschnitt „Konten löschen“ mit Befehl `account-deletions-check` (Aufruf, Exitcodes, Alarm), Hintergrund (Frist, stündlicher Dienst, Neustart holt nach), **Wiederherstellung:** Konten, die nach der Sicherung gelöscht wurden, kommen zurück; Kennungen stehen im Log der Anwendung (`Konto gelöscht: <Kennung>`) und in den gesicherten Protokollen; **es gibt dafür noch keinen Befehl** (Lücke benennen). Abschnitt „Sicherungen und gelöschte Daten“ (Aufbewahrung bestimmt, wann Daten wirklich weg sind). `OperationsHandbookTests` erfasst den neuen Befehl.
- [ ] **Step 2:** `docs/adr/0013-konto-loeschen.md` (Entscheidung: Spalten am Konto statt eigener Tabelle; Data-Protection-Token statt gespeichertem Hash; Hintergrunddienst statt Betriebsbefehl; Verlauf nur mit Art und Zeitpunkt; Widerruf mit Passwort). `docs/security/production-checklist.md`: Abschnitt „Konto löschen/Export“ (abgenommen, Reste: Sicherungen, Wiederherstellung, Verlauf nicht begrenzt, Admin-Protokoll behält Kennungen). `docs/security/review-2026-11.md`: Endpoint-Tabelle um die drei Endpoints.
- [ ] **Step 3:** `Tests/spec-coverage.md`: Zeilen für alle Scenarios, die nicht in `.feature` stehen: „Rückfrage zum Löschen abbrechen“ (`Tests/web/account-deletion.spec.ts`), „Link steht nicht in gespeicherten Nachrichten“, „Löschen scheitert“, „Log enthält keine Adresse“, „Zugestellte Nachricht erscheint im Verlauf“, „Verlauf enthält keine Inhalte“, „Zugestellte Nachricht bleibt weiterhin nicht gespeichert“, „Vermerken scheitert“, „Verlauf endet mit dem Konto“, „Zu viele Exporte“ sowie die vier des Prüfbefehls – jeweils mit **vorhandenem** Dateinamen und Testnamen (`EveryScenario_HasATest` prüft beides).
- [ ] **Step 4:** `dotnet test --project Tests/Domain.Tests` grün (inkl. `SpecCoverageTests`, `OperationsHandbookTests`). **Commit:** `docs: account deletion and export`.

### Task 10: Gegenproben (nur in einer Kopie)

Kopie wie bei Stufe 21 (`…/scratchpad/copy/` mit `node_modules`-Symlink); **nie** im Arbeitsbaum, sonst bleibt ein abgebrochener Lauf als Änderung zurück. Jede Gegenprobe: Schutz entfernen, gezielten Test laufen lassen und **den richtigen Grund** für Rot prüfen (nicht aus einem Nebengrund).

- [ ] a) `SessionService.StartAsync` prüft `DeletionDueAt` nicht → „Anmelden in der Löschfrist“ (Passkey) rot.
- [ ] b) `SignInWithPassword` ignoriert `DeletionPending` → dasselbe Scenario (Passwort) rot.
- [ ] c) `BeginAsync` ohne neuen Security Stamp → „Löschung beantragen“ (zweites Gerät abgemeldet) rot.
- [ ] d) `ExclusiveAsync` im Antrag entfernt → „Zwei Administratoren beantragen gleichzeitig“ rot (**Test vorher ohne die Sperre rot gesehen**, siehe Muster in Stufe 17).
- [ ] e) `IsActiveAdministratorAsync` ohne `DeletionDueAt == null` → „Letzter Administrator…“/Application-Test 5 rot.
- [ ] f) Widerruf ohne Passwortprüfung → „Link ohne richtiges Passwort“ rot.
- [ ] g) `CancelAsync` ohne Bedingung auf die Löschkennung → „Link zweimal verwendet“ rot.
- [ ] h) `ReadCancelToken` ohne Konto-Abgleich → „Link verändert“/Application-Test 9 rot.
- [ ] i) `DiscardForAsync` entfernt → Application-Test (b) bzw. „Konto wird gelöscht“ rot.
- [ ] j) `DeleteAsync` ohne `MessageHistory`-Löschung → „Verlauf endet mit dem Konto“ rot.
- [ ] k) Export mit `PasswordHash`-Feld → Reflexionstest rot.
- [ ] l) `StrongWhenFactorsFilter` entfernt → „Antrag ohne starke Anmeldung“ rot.
- [ ] m) `Cache-Control` entfernt → „Antwort wird nicht zwischengespeichert“ rot.
- [ ] n) Dienst ruft `ProcessDueDeletions` nicht auf → „Nachholen nach Ausfall“ rot.

### Task 11: Spec, Gesamtlauf, Commits

- [ ] **Step 1:** Spec-Status auf `in-progress (umgesetzt am <Datum>, Abnahme offen)`; DoD-Punkte Tests, Gegenproben, Handbuch abhaken.
- [ ] **Step 2:** `scripts/verify.sh` im Hintergrund (>10 min) → **vollständig grün**; Zahlen im Plan unter „Ergebnisse“ notieren.
- [ ] **Step 3: Lokale Daten:** App mit dem **vorhandenen** Volume starten (Anmeldeseite 200 mit Zertifikatsprüfung, `/api/auth/me` 401), Konto nur **lesend** abfragen (`default_transaction_read_only=on`), unverändert; `aspire stop --non-interactive`. Keine Löschung gegen dieses Volume ausführen.
- [ ] **Step 4:** Ergebnisse und Abweichungen ergänzen; `git add -A` (nur die genannten Pfade) und Commits `feat(auth): account deletion and export` (falls noch offen) und `docs: record stage 22 results`. Nicht pushen; dem User berichten und nach Abnahme fragen; **nicht** vorher archivieren.

## Ergebnisse und Abweichungen (Ausführung am 2026-12-17)
- **Task 0, Sicherheitslücke:** Der Build brach ab, weil NuGet seit dem 10.12. für `Microsoft.AspNetCore.Identity.EntityFrameworkCore` 11.0.0 meldet (GHSA-47j5-f64q-w7xc, Denial of Service, mittel, behoben in 11.0.1). Auf Wunsch des Users nur dieses Paket auf 11.0.1 angehoben, **auf eigenem Branch `bugfix/identity-advisory`** (Commit `4d01faf`) und von dort in diesen Branch übernommen; er gehört als eigener Pull Request in `main`. Danach keine anfälligen Pakete mehr. Die Basis-Images der Container sind davon nicht berührt, wurden aber nicht auf dieselbe Meldung geprüft (die Runtime-Pakete 11.0.0 stehen in derselben Meldung).
- **Task 0, Wolverine:** `Inbox.DeleteIncomingEnvelopesAsync` (Sammelaufruf) gibt es nicht, nur `DeleteIncomingEnvelopeAsync` je Nachricht; gelöscht wird in einer Schleife. Gescheiterte Nachrichten der Adresse werden über `DiscardAsync` mit `MessageIds` entfernt (laut Dokumentation haben die Kennungen Vorrang vor allen anderen Angaben der Abfrage). **Dieser Teil ist nicht getestet:** Der Betriebstest prüft nur die Eingangsbox.
- **Task 2, Protokoll:** `ProcessDueDeletions` liefert ein `DeletionRun` (Kennungen und Fehlerarten) statt selbst zu protokollieren, weil Application keine Logging-Abhängigkeit hat und keine neue Paketreferenz hinzukommen sollte. Das Log schreibt `DeletionLog` in der Api.
- **Task 3, Scenarios an anderem Ort:** „Antrag ohne frische Anmeldung“ nur als API-Test (Specs können die Anmeldung nicht altern lassen). „Zweiter Antrag verschiebt nichts“ nur als Application-Test: Nach dem ersten Antrag ist die Sitzung beendet, ein zweiter Antrag ist über die API nicht mehr erreichbar. Die vier Scenarios zum letzten Administrator laufen als Application-Tests und im Betrieb (Task 7), weil die gemeinsame Specs-Umgebung viele Administratoren gleichzeitig enthält.
- **Task 4, Nachrichtenverlauf als Folgeschritt:** Ein Folgeaufruf im Mail-Handler hätte bei einem Datenbankfehler die schon zugestellte Mail wiederholt. Der Verlauf entsteht deshalb in einer eigenen Nachricht (`RecordMessageHistory`), die der Mail-Handler nach dem Versand zurückgibt; das Vermerken scheitert allein.
- **Spec geändert:** (1) „starke Anmeldung“ nur bei Konten mit Passkey oder 2FA (das Scenario mit 2FA und Passwort-Sitzung gibt es nicht). (2) Die Anlagezeit des Kontos fehlt im Export (wird nicht gespeichert). (3) Fünf Scenario-Titel waren schon vergeben und wurden umbenannt. (4) Neu: „Export ohne starke Anmeldung“; die Requirement forderte es, ein Scenario fehlte. (5) Das Modell nennt Spalten statt einer Tabelle.
- **Reihenfolge nicht immer rot zuerst:** Die Specs-Features zu Export und Nachrichtenverlauf entstanden **nach** der Umsetzung (die Application-Tests davor waren rot). Die Gegenproben ersetzen dafür den Nachweis, dass sie fehlschlagen können.
- **Tests:** Application 211, Api 140, Infrastructure 63, Domain 114, Specs und E2E im Gesamtlauf; insgesamt 705 Tests, Frontend 192. Zwei Lücken, die erst beim Planen der Gegenproben auffielen, sind geschlossen: „Frühere Sitzungen bleiben beendet“ nach dem Widerruf (Specs) und der Kontoabgleich im Widerrufstoken gegen die echte Umsetzung (`CancelTokenTests`). Dazu ein Betriebstest mit zwei Administratoren in der echten Datenbank.
- **Gegenproben (nur in einer Kopie), alle rot an der richtigen Prüfung:** Anmeldung ignoriert die Löschfrist (Passwort und Passkey), Antrag ohne Sperre der Verwaltung, ohne neuen Security Stamp, ohne starke Anmeldung (Antrag und Export), ohne frische Anmeldung (Antrag und Export), ohne Begrenzung der Anfragen, Widerruf ohne Passwortprüfung, ohne Abgleich der Löschkennung, Token ohne Kontoabgleich und ohne Ablauf, Löschen ohne wartende Nachrichten zu entfernen (Application und Betrieb), ohne Verlauf zu löschen, mit gelöschtem Admin-Protokoll, trotz letztem Administrator, ohne Abschlussnachricht, Dienst läuft nie, anderer Administrator zählt auch in der Löschfrist (Betrieb), Export mit Passwort-Hash, Verlauf in der Zustellung abgefragt, Intervall über einer Stunde.
- **Zwei Schutzmaßnahmen sind doppelt vorhanden und wurden nicht einzeln belegt:** `Cache-Control: no-store` setzt schon die Middleware für alle `/api`-Antworten; die Gegenprobe wurde erst rot, als beide Stellen fehlten. Die Prüfung der Löschfrist in `AccountSignInManager` erfasst kein Test, weil der neue Security Stamp laufende Sitzungen ohnehin beendet; sie bleibt als zweite Absicherung.
- **Oberfläche (eingebauter Browser, Wegwerf-Datenbank):** Abschnitt „Konto“ (Überschriften waren größer als die Abschnittsüberschrift; nachgezogen), Rückfrage per Tastatur (Fokus auf „Abbrechen“, Escape schließt ohne Wirkung), Antrag führt zur Anmeldeseite mit Hinweis, Widerrufsseite (Token verschwindet aus der Adresszeile, Fokus auf der Überschrift), Export mit `no-store` und Dateinamen, DE und EN, 375 px ohne Überlauf. **Screenreader nicht geprüft.** Dabei wurde versehentlich zuerst „Überall abmelden“ ausgelöst (Selektor traf den ersten Knopf der Seite); folgenlos, nur Wegwerf-Datenbank.
- **Grenzen, die bleiben:** Der Nachrichtenverlauf ist nicht begrenzt. Es gibt keinen Befehl, der nach einer Wiederherstellung gelöschte Konten erneut löscht.
- **Gesamtlauf:** `scripts/verify.sh`: Build, 705 Tests, 192 Frontend-Tests und Frontend-Build grün. Bei den Betriebstests war **ein** Test rot: `ObsoleteConfirmation_IsNotSent` (nur im Gesamtlauf, allein grün; zweimal reproduziert). Mit einer Diagnose im Test ließ sich die Ursache belegen: Die Bestätigungsmail wurde nach dem Start des Mailservers zugestellt, weil die Bedingung „genau eine wartende Nachricht“ schon von einer **fremden** Nachricht erfüllt war, nämlich der Abschlussnachricht meines Betriebstests `DueAccount_IsDeletedAfterARestart_…`, die wegen des angehaltenen Mailservers noch offen lag. Der Test wartet jetzt nach dem Start des Mailservers, bis nichts mehr offen ist (`finally`). Danach liefen **alle 136 Betriebstests in einem einzelnen Lauf grün**. `scripts/verify.sh` selbst wurde nach dieser Änderung (nur an einem Betriebstest) nicht noch einmal vollständig wiederholt.
- **Versehen im Lauf:** Ein dritter Betriebstest-Lauf startete, solange der zweite noch lief (gleiches Compose-Projekt `app-prod-test`); der dritte scheiterte erwartbar beim Start. Danach habe ich den laufenden Prozess beendet und nur die Container, Netze und Volumes mit dem Präfix `app-prod-test` entfernt. Daten außerhalb dieses Präfixes habe ich nicht berührt.
- **Lokale Daten:** `app-postgres-data` wurde **nicht gestartet**, weil die App in der Entwicklung die neue Migration beim Start anwendet und das Schema des echten Volumes ändern würde. Stattdessen: Volume nur lesend in ein neues Volume kopiert, darauf eine PostgreSQL-18.6-Instanz gestartet (lokaler Zugang in der **Kopie** auf `trust` gesetzt), die Migration `AddAccountDeletion` als idempotentes SQL angewendet. Ergebnis: Konto `admin@example.test` bestätigt, Passkey und Rolle vorhanden, keine Löschfrist, `MessageHistory` leer, Migration eingetragen. Kopie und Container danach entfernt; das Original blieb unberührt. **Beim nächsten Start der App mit dem echten Volume wird die Migration dort angewendet** (neue Spalten, eine neue Tabelle, keine Datenänderung).

