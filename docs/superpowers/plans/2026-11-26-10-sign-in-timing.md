# Zeitunterschied bei der Anmeldung angleichen (Review L2) – Implementierungsplan (Stufe 10)

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** An der Dauer fehlgeschlagener Passwort-Anmeldungen lässt sich nicht mehr erkennen, ob es zu einer Adresse ein Konto gibt.

**Architecture:** Unbekannte Adressen durchlaufen dieselbe Folge wie vorhandene Konten: Zeilensperre, „gesperrt?“, Hash innerhalb der Sperre, Fehlversuch zählen, nach fünf Fehlversuchen 15 Minuten gesperrt und der Ersatz-Hash außerhalb der Sperre. Die Zählregel ist ein Value Object in der Domain; gespeichert wird in einer eigenen Tabelle, nur unter einem Hash der Adresse.

**Tech Stack:** unverändert; **keine neuen Pakete, keine Downloads.** Eine neue EF-Migration.

**Spec:** `UserStories/account-authentication.openspec.md`, Requirement „Anmeldung mit Passwort“. Befund und Messung: `docs/security/review-2026-11.md`, Abschnitt „L2: Messung“.

## Global Constraints
- Branch `feature/account-authentication`; nicht pushen, nicht mergen. Conventional Commits mit `Co-Authored-By: Claude Sonnet 5.5 <noreply@anthropic.com>`. Commit nur nach grünem Lauf (`&&`).
- Test vor Implementierung, jeden neuen Test zuerst rot sehen. Alle Tests in `Tests/`.
- Vor Testläufen `aspire stop --non-interactive`. Proben nur mit `Persistence__UseVolume=false`; `app-postgres-data` weder einbinden noch löschen.
- Von unbekannten Adressen wird **kein Klartext** gespeichert oder geloggt.
- Grenzen wie bei Konten: 5 Fehlversuche, 15 Minuten, aus `IdentityOptions.Lockout` gelesen.
- Bestehende Migrationen nicht ändern.

## Entwurfsentscheidungen
| Frage | Entscheidung | Grund |
|---|---|---|
| Speicherort | Tabelle `UnknownSignIns` in PostgreSQL, **nicht** im Arbeitsspeicher | Gleiche Datenbankschritte wie bei Konten, gilt über Neustarts und Instanzen, kein Verdrängen durch Fluten. |
| Schlüssel | SHA-256 der Adresse in Großbuchstaben | Kein Klartext. **Pseudonym, nicht anonym:** Eine vermutete Adresse lässt sich nachrechnen. |
| Aufbewahrung | 24 Stunden seit dem letzten Versuch, Aufräumen stündlich im Hintergrund | Begrenzt das Wachstum. Nicht beim Anmelden aufräumen: Das kostete nur unbekannte Adressen Zeit. |
| Nachricht | keine | Es gibt kein Postfach, dem sie gelten dürfte. |

**Wachstum:** je unbekannter Adresse höchstens eine Zeile; das Rate Limit erlaubt je Quelle höchstens 20 Anmeldungen pro Minute, also höchstens 28 800 neue Zeilen je Quelle in 24 Stunden.

## Erfolgskriterium (vorab festgelegt)
Drei Szenarien, jeweils **zwei Läufe**, vorhandene und unbekannte Adresse abwechselnd, Reihenfolge je Runde getauscht:

| | Szenario | Zurücksetzen vor jeder Runde |
|---|---|---|
| S1 | 15 gleichzeitige falsche Anmeldungen, 20 Runden | beide Zähler und Sperren auf null |
| S2 | wie S1, beide bereits gesperrt | beide gesperrt |
| S3 | einzelne falsche Anmeldungen nacheinander, 40 Runden | beide Zähler und Sperren auf null |

Ein Szenario gilt als **nicht unterscheidbar**, wenn in beiden Läufen **beides** zutrifft:
1. Verhältnis der Mediane zwischen 0,90 und 1,10.
2. Die vorhandene Adresse ist in 5 bis 15 von 20 Runden langsamer (S3: 13 bis 27 von 40). Bei reinem Zufall liegt ein Lauf mit rund 99 % bzw. 98 % Wahrscheinlichkeit in diesem Bereich. Fällt genau ein Lauf knapp heraus, einmal beide Läufe wiederholen und **alle** Werte notieren.

**Entscheidung nach der Messung:**
- Alle drei erfüllt → L2 ist behoben.
- Nicht alle erfüllt, aber kein Szenario schlechter als vorher → Änderung behalten, L2 **teilweise** behoben, Werte nennen.
- Ein Szenario wird deutlicher unterscheidbar als vorher → **anhalten**, nichts committen, berichten.

---

### Task 1: Ausgangsmessung

**Files:** nur Wegwerfprogramm im Scratchpad (`timing/`; falls nicht mehr vorhanden, neu anlegen)

- [ ] **Step 1:** App mit `Persistence__UseVolume=false RateLimit__PermitLimit=100000 aspire start --non-interactive`. Konto `probe-zeit@example.test` registrieren; unbekannt: `probe-niemand@example.test`.
- [ ] **Step 2:** Messprogramm: je Anfrage vorher das Antiforgery-Token holen, dann gemeinsam senden; Dauer bis zur letzten Antwort; alle Antworten 401. Zurücksetzen per `psql` im Postgres-Container: Konto `UPDATE "AspNetUsers" SET "LockoutEnd"=NULL,"AccessFailedCount"=0` (S2: `"LockoutEnd"=now()+interval '15 minutes'`); ab Task 3 zusätzlich dasselbe für `"UnknownSignIns"` (Spalten `"LockedUntil"`, `"Failures"`). Ausgabe je Adresse: Median, Minimum, Maximum, Verhältnis, „vorhandene langsamer in n Runden“. Drei Aufwärmrunden werden nicht gezählt.
- [ ] **Step 3:** S1 bis S3 zweimal messen und notieren. Vor Task 3 gibt es für unbekannte Adressen nichts zurückzusetzen. In S2 heißt „unbekannt gesperrt“ dann: kein Unterschied zu S1.

### Task 2: Zählregel und Anmeldeweg

**Files:** Create: `src/Domain/Accounts/FailureState.cs`, `src/Application/Abstractions/IUnknownSignInStore.cs`, `src/Application/Features/Session/UnknownAccountGate.cs`, `src/Infrastructure/Identity/UnknownSignInStore.cs` (zunächst ohne Funktion), `Tests/Domain.Tests/FailureStateTests.cs`, `Tests/Application.Tests/FakeUnknownSignIns.cs`; Modify: Spec, `SignInWithPassword.cs`, `src/Api/Program.cs`, `Tests/Application.Tests/{SignInTests,BlockedSignInTests,ConfirmationTests,MessageLoggingTests}.cs` und weitere Aufrufer des Handlers, `Tests/Specs/Steps/ParallelSignInSteps.cs`, `Tests/spec-coverage.md`

**Interfaces – Produces:**
```csharp
public readonly record struct FailureState(int Failures, DateTimeOffset? LockedUntil)
{
    public bool IsLocked(DateTimeOffset now);
    public FailureState AfterFailure(int maximum, TimeSpan lockout, DateTimeOffset now);
}

public interface IUnknownSignInStore
{
    Task<T> ExclusiveAsync<T>(EmailAddress email, Func<Task<T>> action);
    Task<bool> IsLockedAsync(EmailAddress email);
    Task RegisterFailureAsync(EmailAddress email);
}

public static Task UnknownAccountGate.SpendAsync(
    EmailAddress email, string password, IAccountDirectory accounts, IUnknownSignInStore unknown);
```
`SignInWithPasswordHandler.Handle` bekommt als letzten Parameter `IUnknownSignInStore unknown`.

- [ ] **Step 1: Spec.** An das Requirement „Anmeldung mit Passwort“ anhängen: „Fehlgeschlagene Anmeldungen für unbekannte Adressen MUST nach derselben Zähl- und Sperrregel verarbeitet werden wie für vorhandene Konten. Von unbekannten Adressen MUST NOT der Klartext gespeichert werden.“
```markdown
##### Scenario: Wiederholte Versuche für eine unbekannte Adresse
- **WHEN** viele falsche Passwörter gleichzeitig für eine unbekannte Adresse eingehen
- **THEN** werden sie wie bei einem vorhandenen Konto verarbeitet: höchstens 5 nacheinander, danach gilt die Sperre
- **AND** die Adresse wird nicht im Klartext gespeichert
```
In `Tests/spec-coverage.md` verweist das Scenario auf das Reqnroll-Scenario gleichen Namens aus Task 3 (dann ist dort keine Zeile nötig).
- [ ] **Step 2: Rote Domain-Tests.** Nach 4 Fehlversuchen nicht gesperrt; der 5. sperrt 15 Minuten und setzt den Zähler auf 0 (wie `UserManager.AccessFailedAsync`); gesperrt bis kurz vor Ablauf, danach nicht mehr; nach Ablauf zählt es wieder von vorn.
- [ ] **Step 3: Rote Application-Tests** mit `FakeUnknownSignIns` (Semaphore als Sperre, `FailureState`, zählt `LockedChecks` und `Failures`) und `FakeAccounts.HashSpent`; der Fake merkt sich, wie viele Hashes **innerhalb** seiner Sperre liefen:
  1. 7 Versuche nacheinander: 5 Hashes unter der Sperre, 2 außerhalb.
  2. 15 gleichzeitige Versuche: genau 5 unter der Sperre.
  3. Ungültige Adresse und Passwort über 128 Zeichen: kein Zugriff auf den Speicher, ein Hash.
  4. Jede Antwort ist `SignInDenied`, keine Nachricht in der Outbox.
  5. Vorhandenes Konto: kein Zugriff auf den Speicher.
- [ ] **Step 4: Implementierung.**
```csharp
public readonly record struct FailureState(int Failures, DateTimeOffset? LockedUntil)
{
    public bool IsLocked(DateTimeOffset now) => LockedUntil > now;

    public FailureState AfterFailure(int maximum, TimeSpan lockout, DateTimeOffset now) =>
        Failures + 1 >= maximum ? new(0, now + lockout) : this with { Failures = Failures + 1 };
}

public static class UnknownAccountGate
{
    /// <summary>
    /// Dieselbe Folge wie bei einem vorhandenen Konto, damit die Dauer nichts über dessen Existenz verrät.
    /// </summary>
    public static async Task SpendAsync(
        EmailAddress email, string password, IAccountDirectory accounts, IUnknownSignInStore unknown)
    {
        var wasLocked = await unknown.ExclusiveAsync(email, async () =>
        {
            if (await unknown.IsLockedAsync(email)) return true;
            accounts.SpendPasswordHashTime(password);
            await unknown.RegisterFailureAsync(email);
            return false;
        });
        // Wie beim gesperrten Konto: außerhalb der Sperre.
        if (wasLocked) accounts.SpendPasswordHashTime(password);
    }
}
```
Im Handler, in dieser Reihenfolge:
```csharp
var valid = EmailAddress.TryCreate(command.Email, out var email);
var account = valid ? await accounts.FindByEmailAsync(email) : null;

// Überlange Eingaben begrenzen die Hash-Last.
if (password.Length > 128)
{
    accounts.SpendPasswordHashTime("");
    return new SignInDenied();
}

if (account is null)
{
    if (valid) await UnknownAccountGate.SpendAsync(email, password, accounts, unknown);
    else accounts.SpendPasswordHashTime(password);
    return new SignInDenied();
}
```
`UnknownSignInStore` vorerst: `ExclusiveAsync` ruft nur `action()` auf, `IsLockedAsync` liefert `false`. In `Program.cs` `AlwaysUseServiceLocationFor<IUnknownSignInStore>()`, in `AddInfrastructure` registrieren.
- [ ] **Step 5:** Domain- und Application-Tests grün. Noch **kein** Commit (der Speicher ist ohne Funktion).

### Task 3: Speicher, Migration, Aufräumen

**Files:** Create: `src/Infrastructure/Identity/{UnknownSignIn,UnknownSignInCleanup}.cs`, Migration `AddUnknownSignIns`, `Tests/Specs/Features/UnbekannteAdressen.feature`, `Tests/Specs/Steps/UnknownAddressSteps.cs`; Modify: `AppDbContext.cs`, `UnknownSignInStore.cs`, `DependencyInjection.cs`

**Interfaces – Produces:** `public sealed class UnknownSignIn { string Key; int Failures; DateTimeOffset? LockedUntil; DateTimeOffset LastAttemptAt; }`; `public static Task<int> UnknownSignInStore.RemoveExpiredAsync(AppDbContext database, DateTimeOffset now, CancellationToken ct)`.

- [ ] **Step 1: Rote Specs** (Scenario „Wiederholte Versuche für eine unbekannte Adresse“):
  - 15 gleichzeitige falsche Anmeldungen → alle 401; in `"UnknownSignIns"` genau eine neue Zeile mit `"LockedUntil"` in der Zukunft und `"Failures" = 0`; der Schlüssel ist 64 Hex-Zeichen; keine Spalte enthält die Adresse (Groß- und Kleinschreibung ignorieren).
  - Dieselbe Adresse in anderer Schreibweise erzeugt keine zweite Zeile.
  - Aufräumen: Zeile mit `"LastAttemptAt"` vor 25 Stunden einfügen, `RemoveExpiredAsync` gegen die Testdatenbank → diese Zeile weg, eine 23 Stunden alte bleibt.
- [ ] **Step 2: Entity und Migration.** Tabelle `UnknownSignIns`, Primärschlüssel `Key` (max. 64), Index auf `LastAttemptAt`.
`ASPNETCORE_ENVIRONMENT=Development dotnet ef migrations add AddUnknownSignIns --project src/Infrastructure --startup-project src/Api --output-dir Migrations`
Erwartet: nur `CreateTable` und `CreateIndex`. Anderes → anhalten.
- [ ] **Step 3: Speicher.** `ExclusiveAsync` wie bei Konten über eine Zeilensperre:
```csharp
public async Task<T> ExclusiveAsync<T>(EmailAddress email, Func<Task<T>> action)
{
    var key = KeyOf(email);
    var now = time.GetUtcNow();
    await using var transaction = await database.Database.BeginTransactionAsync();
    // Legt die Zeile an oder sperrt die vorhandene; parallele Erstversuche warten hier aufeinander.
    await database.Database.ExecuteSqlAsync($"""
        INSERT INTO "UnknownSignIns" ("Key", "Failures", "LastAttemptAt") VALUES ({key}, 0, {now})
        ON CONFLICT ("Key") DO UPDATE SET "LastAttemptAt" = {now}
        """);
    var result = await action();
    await transaction.CommitAsync();
    return result;
}

private static string KeyOf(EmailAddress email) =>
    Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(email.Value.ToUpperInvariant())));
```
`IsLockedAsync` liest die Zeile ohne Änderungsverfolgung und fragt `FailureState.IsLocked`. `RegisterFailureAsync` liest sie, wendet `AfterFailure(options.Lockout.MaxFailedAccessAttempts, options.Lockout.DefaultLockoutTimeSpan, now)` an und speichert.
- [ ] **Step 4: Aufräumen.**
```csharp
public static Task<int> RemoveExpiredAsync(AppDbContext database, DateTimeOffset now, CancellationToken ct)
{
    var limit = now - TimeSpan.FromHours(24);
    return database.UnknownSignIns.Where(u => u.LastAttemptAt < limit).ExecuteDeleteAsync(ct);
}
```
`UnknownSignInCleanup : BackgroundService`: `PeriodicTimer` mit 1 Stunde; je Durchlauf ein Scope. Fehler außer Abbruch **loggen** und beim nächsten Takt weitermachen (ein Fehler darf den Host nicht beenden). Registrieren nur, wenn ein Connection String `appdb` vorhanden ist. Der erste Durchlauf kommt nach 1 Minute, damit häufige Neustarts das Aufräumen nicht verhindern.
- [ ] **Step 5:** `dotnet test --solution App.slnx` → grün. **Gegenprobe:** nur die Transaktion entfernen. Das `INSERT` bleibt, die Zeilensperre endet dann sofort. Das Scenario mit 15 gleichzeitigen Versuchen muss rot werden (falscher Zählerstand oder keine Sperre). Ein Entfernen auch des `INSERT` bewiese nichts, weil dann schon die Zeile fehlt. Wird es nicht verlässlich rot, den Test deterministisch machen (Zeile in eigener Verbindung sperren, wie in `FactorProtectionSteps`). **Commit** `fix(auth): treat unknown addresses like accounts when counting failures`

### Task 4: Messung, übrige Endpoints, Doku

**Files:** Modify: `docs/security/{review-2026-11.md,production-checklist.md}`, `docs/adr/0001-cookie-sitzung.md` nur falls betroffen, neu `docs/adr/0006-anmeldeversuche-unbekannter-adressen.md`, `README.md`, `.claude/skills/sec-agent/SKILL.md`, dieser Plan

- [ ] **Step 1:** S1 bis S3 erneut zweimal messen (jetzt mit Zurücksetzen beider Tabellen) und das Erfolgskriterium anwenden. Entscheidung wie oben.
- [ ] **Step 2: Nur messen, nichts ändern:** `forgot-password`, `resend-confirmation` und `register`, je 40 abwechselnde Einzelanfragen für eine vorhandene und eine unbekannte Adresse (Mailgrenze beachten: API vor jedem Lauf neu starten und die ersten drei Anfragen je Art getrennt ausweisen). Diese Wege wurden bisher nie auf Zeitunterschiede geprüft. Ergebnis als eigenen Befund in den Review-Bericht.
- [ ] **Step 3:** ADR 0006 (Entscheidungen und Restrisiken aus diesem Plan), Review-Bericht, Checkliste, README, Skill, Ergebnisse unten in diesem Plan. `dotnet test --solution App.slnx` dreimal grün. **Commit** `docs: record stage 10 results`

## Was danach offen bleibt
- **Alter der Zähler:** Bei Konten bleiben Fehlversuche bis zur nächsten erfolgreichen Anmeldung stehen, bei unbekannten Adressen höchstens 24 Stunden seit dem letzten Versuch. Wer vier Versuche macht, länger als 24 Stunden wartet und dann misst, kann den Unterschied wieder sehen.
- **Andere Spuren:** Konten erzeugen beim Sperren eine Nachricht. Wer das Postfach nicht hat, sieht sie nicht; die Messung zeigt, ob ihr Einstellen messbar ist.
- **Datenbankschritte** sind ähnlich, aber nicht identisch (Identity prüft beim Speichern eines Kontos zusätzlich). Maßgeblich ist die Messung, und sie gilt nur lokal.
- **Andere Endpoints** werden in Task 4 nur gemessen.

---

## Ergebnisse (2026-11-26)

**L2 ist teilweise behoben.** S2 und S3 sind nach dem Kriterium nicht mehr unterscheidbar, S1 nicht verlässlich. Kein Szenario wurde schlechter, deshalb bleibt die Änderung. Alle Messwerte stehen im Review-Bericht.

**Prüfungen:** 425 .NET-Tests grün. Migration `AddUnknownSignIns` enthält nur `CreateTable` und `CreateIndex`. Die Proben liefen mit Wegwerf-Volume.

**Abweichungen:**
- Messung S1: Der erste Lauf fiel mit 18 von 20 heraus. Das ist nicht „knapp“, deshalb gab es keine Wiederholung zum Bestehen. Stattdessen wurden zwei weitere Durchgänge gemessen und **alle** Werte gewertet.
- Task 3: Mit nur gleichzeitig abgeschickten Anfragen fiel die fehlende Sperre in 3 von 5 Läufen auf. Der Test hält jetzt die Zeile in eigener Verbindung fest: ohne Sperre 5 von 5 rot, mit Sperre 3 von 3 grün.
- `ParallelSignInSteps` übergibt für den neuen Parameter `null`: Bei vorhandenen Konten wird er nicht benutzt.
- Task 4: Statt die ersten drei Anfragen je Art getrennt auszuweisen, trifft unter der Mailgrenze jede Anfrage ein anderes Konto. Der ausgeschöpfte Zustand wurde zusätzlich gemessen.
- Neuer Befund L6 (Registrierung), nur gemessen und nicht geändert. Die Vermutung aus der Planfreigabe, „Passwort vergessen“ könne auffallen, bestätigte sich nicht.
- Ein Application-Test aus Task 2 war flackerhaft (7 von 60 Läufen rot; aufgefallen im ersten der abschließenden Läufe): Der Fake verglich einen gemeinsamen Hash-Zähler und zählte Hashes mit, die andere Versuche außerhalb der Sperre berechneten. Er erfasst jetzt je Aufrufweg (`AsyncLocal`). Danach 200 von 200 grün; ohne Hash unter der Sperre 10 von 10 rot. Die Anwendung war nicht betroffen.
