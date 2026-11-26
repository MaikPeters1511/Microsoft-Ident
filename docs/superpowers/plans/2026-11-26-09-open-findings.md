# Offene Befunde und Fehler – Implementierungsplan (Stufe 9)

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Die falsche Anweisung in der Beförderungsmail, den Passkey-401-Fehler und die Review-Befunde L1–L5 beheben, den ersten Administrator benachrichtigen, das Startbundle unter das Budget bringen und die manuellen Prüfungen vorbereiten.

**Architecture:** Jeder Befund ist ein eigener Task mit eigenem Test und Commit. L1 bindet jede neue Sitzung an den Security Stamp, mit dem die Anmeldedaten geprüft wurden. Die Mailgrenze ist eine reine Klasse in der Application-Schicht; vorübergehende Zustellfehler kennt nur die Infrastructure.

**Tech Stack:** unverändert; **keine neuen Pakete, keine Downloads.**

**Spec:** `UserStories/account-authentication.openspec.md`. Befunde: `docs/security/review-2026-11.md`.

## Global Constraints
- Branch `feature/account-authentication`; nicht pushen, nicht mergen. Conventional Commits mit `Co-Authored-By: Claude Sonnet 5.5 <noreply@anthropic.com>`. Commit nur nach grünem Lauf (`&&`).
- Test vor Implementierung, jeden neuen Test zuerst rot sehen. Alle Tests in `Tests/`. Texte DE und EN.
- Neue Spec-Scenarios bekommen eine Zeile in `Tests/spec-coverage.md`.
- Vor Testläufen `aspire stop --non-interactive`. Das Volume `app-postgres-data` nicht löschen und in Proben nicht einbinden (`Persistence__UseVolume=false`).
- Nachrichten und Logs enthalten weder Passwörter, Codes noch frei wählbare Passkey-Namen.

## Entschieden (2026-11-26)
| Frage | Entscheidung |
|---|---|
| L4 | Nur Wiederholungen erweitern, **keine** dauerhafte Outbox. |
| L3 | **3 Nachrichten je 15 Minuten**, je Nachrichtenart und Empfänger; gleiche Antwort, Überzählige werden verworfen; je API-Instanz. |
| Erster Administrator | Bekommt eine Nachricht mit seinen Anmeldeverfahren. |

## Nicht Teil dieses Plans
- **Untergeschobenen Faktor erkennen:** technisch nicht möglich. Task 1 sorgt dafür, dass die Anleitung dazu stimmt.
- **Tests mit echtem Authenticator, Authenticator-App und VoiceOver:** brauchen Geräte und eine Person. Task 9 liefert die Checkliste.
- **Spec archivieren:** erst nach deiner Abnahme.
- **Lokales Testkonto `browsertest@example.test`:** bleibt unverändert; Zurücksetzen löschte alle lokalen Konten.

---

### Task 1: Richtige Anleitung bei fremden Faktoren, Nachricht an den ersten Administrator

**Fehler aus Stufe 8:** Die Mail sagt „Kennst du eines nicht, entferne es“. Hat das Konto **nur** den fremden Faktor, verlangt `AdminFactorProtectionFilter` dafür eine starke Anmeldung. Mit dem Passwort allein ist weder Entfernen noch Hinzufügen möglich (403).

**Files:** Modify: Spec, `src/Application/Features/Mail/{AccountMail,MailTexts}.cs`, `src/Application/Features/Administration/InitialAdministrator.cs`, `src/Api/Program.cs`, `README.md`, `docs/security/production-checklist.md`; Test: `Tests/Application.Tests/AdministrationTests.cs`, `Tests/Specs/Features/` (Rollen), `Tests/spec-coverage.md`

**Interfaces:** Produces: `AccountMailKind.InitialAdministratorGranted`; `EnsureInitialAdministratorHandler.Handle(EnsureInitialAdministrator, InitialAdministrator, IAccountDirectory, IAdministrationStore, IPasskeyService, IMailOutbox)`.

- [ ] **Step 1: Beleg als Scenario.** Konto mit nur einem „fremden“ Passkey befördern, mit Passwort anmelden, Passkey löschen und Passkey-Optionen anfordern → beide 403 `admin.strong_authentication_required`. Dieser Test ist **von Anfang an grün**: Er hält das Verhalten fest, auf dem der neue Text beruht.
- [ ] **Step 2: Spec.** „Rollen“ ergänzen: „Bei der Vergabe an den ersten Administrator MUST eine Nachricht mit den vorhandenen Anmeldeverfahren an das Konto gehen.“ Scenario:
```markdown
##### Scenario: Nachricht an den ersten Administrator
- **GIVEN** es gibt keinen Administrator, und das konfigurierte Konto ist bestätigt und hat einen zweiten Faktor
- **WHEN** die Anwendung startet
- **THEN** erhält das Konto eine Nachricht, die seine Anmeldeverfahren nennt
```
- [ ] **Step 3: Rote Tests.** Application: Bootstrap stellt genau eine Mail `InitialAdministratorGranted` mit `Factors` ein; ohne Vergabe keine. Texte beider Beförderungsarten in DE und EN: enthalten **nicht** „entferne es“ / „remove it,“; `AdministratorGranted` enthält „sperrt oder dir die Rolle entzieht“ / “block your account or remove your role”; `InitialAdministratorGranted` enthält „an den Betrieb“ / “the operator”. Specs: das neue Scenario (Mailpit, Betreff „Du bist der erste Administrator“).
- [ ] **Step 4: Texte.** Gemeinsamer Anfang wie bisher (Anzahl, Daten, 2FA-Stand, „Du wurdest abgemeldet. Prüfe nach der Anmeldung diese Verfahren.“), dann:

| Art | DE | EN |
|---|---|---|
| `AdministratorGranted` | Kennst du eines nicht und hast du ein eigenes: Melde dich mit dem eigenen an, entferne das fremde und ändere dein Passwort. Hast du kein eigenes, kannst du das fremde nicht selbst entfernen. Wende dich sofort an eine andere Person mit Administratorrolle, damit sie dein Konto sperrt oder dir die Rolle entzieht. | If you do not recognize one and have one of your own: sign in with yours, remove the other one and change your password. If you have none of your own, you cannot remove the other one yourself. Immediately ask another administrator to block your account or remove your role. |
| `InitialAdministratorGranted` | Kennst du eines nicht und hast du ein eigenes: Melde dich mit dem eigenen an, entferne das fremde und ändere dein Passwort. Hast du kein eigenes, kannst du das nicht selbst beheben. Wende dich sofort an den Betrieb der Anwendung. | If you do not recognize one and have one of your own: sign in with yours, remove the other one and change your password. If you have none of your own, you cannot fix this yourself. Contact the operator of the application immediately. |

Betreff `InitialAdministratorGranted`: „Du bist der erste Administrator“ / “You are the first administrator”.
- [ ] **Step 5: Versand.** `InitialAdministrator.cs`: Ergebnis von `ExclusiveAsync` auswerten, nur bei `true` nach der Transaktion:
```csharp
var factors = new SignInFactors([.. (await passkeys.ListAsync(account.Id)).Select(p => p.CreatedAt)],
    account.TwoFactorEnabled);
await outbox.QueueAsync(new(AccountMailKind.InitialAdministratorGranted, account.Email, account.Language.Code, null, factors));
```
`Program.cs`: Wolverine versendet erst nach dem Start. Deshalb Migration wie bisher, dann `await app.StartAsync();`, den Bootstrap in einem neuen Scope (Outbox aus `IMailOutbox`) und `await app.WaitForShutdownAsync();` statt `app.Run()`.
- [ ] **Step 6: Betrieb.** README und Checkliste: Notfall, wenn der erste Administrator nur einen fremden Faktor hat: `Admin:InitialEmail` entfernen, in der Datenbank die Zeile des Kontos in `"AspNetUserRoles"` löschen (wirkt sofort, die Rolle wird je Anfrage gelesen), dann fremden Faktor entfernen und Passwort ändern.
- [ ] **Step 7:** `dotnet test --solution App.slnx` → grün. **Commit** `fix(admin): correct the advice on unknown factors and notify the first administrator`

---

### Task 2: Passkey-Anmeldung trotz widerrufenem Sitzungscookie

**Ursache (Hypothese aus der Messung in Stufe 8):** Scheitert die Stamp-Prüfung, ruft Identity `SignInManager.SignOutAsync()` auf. Das löscht auch das Cookie von `TwoFactorUserIdScheme`, das den Passkey-Vorgang trägt.

**Files:** Modify: `src/Infrastructure/Identity/AccountSignInManager.cs`; Test: `Tests/Specs/Features/` (Passkeys) mit Steps, Spec, `Tests/spec-coverage.md`

- [ ] **Step 1: Spec-Scenario und roter Test.**
```markdown
##### Scenario: Passkey-Anmeldung mit einer inzwischen widerrufenen Sitzung
- **GIVEN** eine angemeldete Person hat eine Passkey-Anmeldung begonnen, und ihre bisherige Sitzung wird widerrufen
- **WHEN** sie die Passkey-Anmeldung abschließt
- **THEN** ist sie beim ersten Versuch angemeldet
```
Reihenfolge im Step: anmelden → `request-options` → Security Stamp über einen zweiten Client ändern (Passwort ändern) → 3 s warten (Testintervall 2 s) → `sign-in`. Erwartet vor der Änderung: **401**.
- [ ] **Step 2: Ursache belegen.** Im roten Lauf die `Set-Cookie`-Header der Antwort auf die erste Anfrage nach dem Intervall protokollieren: Darin muss `__Host-2fa` gelöscht werden. Ist das nicht so, **anhalten** und neu untersuchen (superpowers:systematic-debugging).
- [ ] **Step 3: Implementierung.** Eine abgelehnte Sitzung beendet nur sich selbst; die Abmeldung durch die Person löscht weiter alles.
```csharp
private const string Rejected = "app.sessionRejected";

public override async Task<ApplicationUser?> ValidateSecurityStampAsync(ClaimsPrincipal? principal)
{
    var user = await base.ValidateSecurityStampAsync(principal) is { BlockedAt: null } found ? found : null;
    if (user is null) Context.Items[Rejected] = true;
    return user;
}

// Der Zwischenzustand hängt selbst am Stamp (2FA) bzw. ist eine einmalige Challenge (Passkey).
public override Task SignOutAsync() => Context.Items.ContainsKey(Rejected)
    ? Context.SignOutAsync(IdentityConstants.ApplicationScheme)
    : base.SignOutAsync();
```
`BlockedSessionTests` braucht dafür einen `HttpContext` im `IHttpContextAccessor` (`new DefaultHttpContext()`).
- [ ] **Step 4: Gegenprüfung.** Zwei weitere Tests grün: Ein offener 2FA-Zwischenstand gilt nach einer Stamp-Änderung **nicht** mehr (vorhandenes Verhalten über `PendingAccountIdAsync`); `logout` löscht `__Host-2fa` weiterhin.
- [ ] **Step 5:** Tests grün. **Commit** `fix(auth): keep a pending sign-in when an old session is rejected`

---

### Task 3: L1 – Sitzung nur für den geprüften Stand

**Problem:** `StartAsync` lädt das Konto neu. Ändert sich der Stamp zwischen Prüfung und Sitzungsbeginn (Passwort-Reset, Sperre), bekommt die Sitzung den **neuen** Stamp und übersteht die Änderung. Außerdem ändert `UnblockAsync` den Stamp nicht, sodass eine so entstandene Sitzung nach dem Entsperren wieder gilt.

**Files:** Modify: `src/Application/Abstractions/{ISessionService,IPasskeyService,IAccountDirectory}.cs`, `src/Application/Features/Session/{SignInWithPassword,SignInWithSecondFactor}.cs`, `src/Application/Features/Passkeys/SignInWithPasskey.cs`, `src/Infrastructure/Identity/{AccountDirectory,SessionService,PasskeyService,AdministrationStore}.cs`, `src/Api/Endpoints/{SessionEndpoints,PasskeyEndpoints}.cs`; Test: `Tests/Application.Tests/{SignInTests,BlockedSignInTests,PasskeyTests,SecondFactorTests,Fakes,FakePasskeys}.cs`, neu `Tests/Infrastructure.Tests/SessionStartTests.cs`, `Tests/Specs` (Entsperren)

**Interfaces:**
- `AccountRef` bekommt als letzten Parameter `string Stamp = ""` (gefüllt in `AccountDirectory.ToRef` aus `SecurityStamp`).
- `record SignInAllowed(string AccountId, string Stamp)`, `record SecondFactorRequired(string AccountId, string Stamp)`.
- `record PendingSignIn(string AccountId, string Stamp)`; `record VerifiedSignIn(string AccountId, string Stamp)`.
- `Task<bool> ISessionService.StartAsync(string accountId, SignInMethod method, string stamp)`; `StartPendingSecondFactorAsync(string accountId, string stamp)`; `Task<PendingSignIn?> PendingAsync()` (ersetzt `PendingAccountIdAsync`).
- `record SignInWithSecondFactor(string? AccountId, string? Stamp, string? Code, bool IsRecoveryCode)` (weiter mit `ToString()`-Override).
- `Task<VerifiedSignIn?> IPasskeyService.VerifyAssertionAsync(string)`; `SignInWithPasskeyHandler.Handle` liefert `VerifiedSignIn?`.

- [ ] **Step 1: Rote Tests.** (a) Infrastructure (Aufbau wie `BlockedSessionTests`, dazu ein `DefaultHttpContext` und ein unverbundener `AppDbContext`): `StartAsync` mit veraltetem Stamp liefert `false` und stellt kein Cookie aus; mit aktuellem `true`. (b) Application: Passwort-Anmeldung liefert den Stamp, der nach der Prüfung galt. (c) Application: zweiter Faktor mit Zwischenstand-Stamp, der nicht mehr gilt, liefert `false`, auch wenn der Code stimmt und sich der Stamp erst **während** der Prüfung ändert (Fake ändert ihn in `VerifyAuthenticatorCodeAsync`). (d) Specs: Entsperren ändert `"SecurityStamp"` in der Datenbank.
- [ ] **Step 2: Implementierung.**
```csharp
public async Task<bool> StartAsync(string accountId, SignInMethod method, string stamp)
{
    var user = await RequireAsync(accountId);
    // Nur ein schon verfolgtes Konto kann veraltet sein; sonst kam es gerade frisch aus dem Speicher.
    if (database.Entry(user).State != EntityState.Detached) await database.Entry(user).ReloadAsync();
    // Das Cookie entsteht aus genau diesem geladenen Stand. Eine spätere Änderung beendet es.
    if (user.SecurityStamp != stamp || user.BlockedAt is not null) return false;
    // wie bisher: Methode und Zeit in die Properties, SignInWithClaimsAsync
    return true;
}
```
Endpoints: bei `false` 401 `credentials.invalid`. Passwort-Handler: Stamp aus `current` (nach der Kontosperre). Zweiter Faktor: vor und nach `CredentialGate` muss `account.Stamp == command.Stamp` gelten; **nach** der Prüfung mit neu gelesenem Konto. Passkey: Stamp aus `result.User` der Identity-Prüfung. `UnblockAsync`: `UpdateSecurityStampAsync` statt `UpdateAsync` (speichert die übrigen Felder mit).
- [ ] **Step 3:** Kommentare in `SignInWithPassword.cs` und ADR 0005 („Spätere Änderungen sieht er nicht“) an das neue Verhalten anpassen.
- [ ] **Step 4:** Alle Tests grün, besonders Anmeldung mit 2FA, Wiederherstellungscode und Passkey (keine dieser Prüfungen darf den Stamp selbst ändern). Gegenprobe: Vergleich in `StartAsync` entfernen → Test (a) rot. **Commit** `fix(auth): bind a new session to the verified security stamp`

---

### Task 4: L3 – Mailgrenze, gleitendes Fenster, IPv6, 2FA-Änderungen

**Files:** Create: `src/Application/Features/Mail/MailQuota.cs`; Modify: Spec, `RegisterAccount.cs`, `ResendConfirmation.cs`, `RequestPasswordReset.cs`, `src/Api/{Program.cs,Security/AuthRateLimit.cs,Endpoints/TwoFactorEndpoints.cs,OpenApi}`; Test: neu `Tests/Application.Tests/MailQuotaTests.cs`, `Tests/Api.Tests/RateLimitPartitionTests.cs`, `RequestProtectionTests.cs`, `OpenApiTests.cs`, `Tests/Specs`

**Interfaces:** `public sealed class MailQuota(TimeProvider time) { bool TryTake(AccountMailKind kind, string to); }` als Singleton; Parameter der drei anonymen Handler. `public static string AuthRateLimit.PartitionKey(IPAddress? address)`.

- [ ] **Step 1: Spec** (neues Requirement „Begrenzung von Nachrichten“): „Durch anonyme Anfragen ausgelöste Nachrichten MUST je Art und Empfänger auf 3 in 15 Minuten begrenzt sein. Die Antwort MUST dabei unverändert bleiben.“ Scenario: fünfmal „Passwort vergessen“ → fünf gleiche Antworten, drei Nachrichten.
- [ ] **Step 2: Rote Tests.** Quota: drei `true`, vierte `false`; andere Art und anderer Empfänger unabhängig; Groß-/Kleinschreibung zählt nicht; nach 15 Minuten (Fake-`TimeProvider`) wieder frei; 20 parallele Aufrufe ergeben genau 3 `true`. Partition: IPv4 unverändert; zwei IPv6 aus demselben /64 gleich, aus verschiedenen ungleich; IPv4-mapped wie IPv4; `null` → `unknown`. Api: 2FA-Änderung ist über dem Limit 429; OpenAPI-Vertrag nennt 429. Specs: das Scenario.
- [ ] **Step 3: Implementierung.**
```csharp
/// <summary>Gilt je Instanz. Gezählt wird nur für vorhandene Konten, damit ist die Größe begrenzt.</summary>
public sealed class MailQuota(TimeProvider time)
{
    private const int Limit = 3;
    private static readonly TimeSpan Window = TimeSpan.FromMinutes(15);
    private readonly Dictionary<(AccountMailKind, string), Queue<DateTimeOffset>> _sent = [];
    private readonly Lock _gate = new();

    public bool TryTake(AccountMailKind kind, string to)
    {
        var now = time.GetUtcNow();
        lock (_gate)
        {
            var key = (kind, to.ToUpperInvariant());
            if (!_sent.TryGetValue(key, out var times)) _sent[key] = times = new();
            while (times.TryPeek(out var first) && now - first >= Window) times.Dequeue();
            if (times.Count >= Limit) return false;
            times.Enqueue(now);
            return true;
        }
    }
}
```
`TryTake` erst, wenn ein Konto gefunden bzw. angelegt ist. Die Admin-Aktion „Bestätigung erneut senden“ bleibt unbegrenzt.
```csharp
public static string PartitionKey(IPAddress? address)
{
    if (address is null) return "unknown";
    if (address.IsIPv4MappedToIPv6) return address.MapToIPv4().ToString();
    if (address.AddressFamily != AddressFamily.InterNetworkV6) return address.ToString();
    var bytes = address.GetAddressBytes();
    Array.Clear(bytes, 8, 8); // eine Quelle verfügt meist über ein ganzes /64
    return $"{new IPAddress(bytes)}/64";
}
```
`GetSlidingWindowLimiter` mit `PermitLimit = limit, Window = 1 Minute, SegmentsPerWindow = 6`. Die Gruppe der 2FA-Änderungen bekommt `.RequireRateLimiting(AuthRateLimit.Policy)` und `.ProducesProblem(429)`.
- [ ] **Step 4:** Tests grün; bestehende Scenarios, die mehr als drei gleiche Mails an eine Adresse erwarten, fallen hier auf und werden einzeln bewertet. **Commit** `fix(security): limit account mails and tighten the rate limit`

---

### Task 5: L4 – Wiederholung vorübergehender Zustellfehler

**Files:** Create: `src/Application/Abstractions/TransientMailException.cs`, `src/Infrastructure/Mail/MailFailures.cs`; Modify: `SmtpMailSender.cs`, `src/Api/Program.cs`; Test: neu `Tests/Infrastructure.Tests/MailFailureTests.cs`

**Interfaces:** `public sealed class TransientMailException(Exception inner) : Exception("Zustellung vorübergehend fehlgeschlagen", inner)`; `public static bool MailFailures.IsTransient(Exception e)`.

- [ ] **Step 1: Rote Tests.** `true`: `SocketException`, `IOException`, `TimeoutException`, `SslHandshakeException`, `SmtpProtocolException`, `SmtpCommandException` mit Status 4xx. `false`: `SmtpCommandException` mit 5xx, `InvalidOperationException`, `OperationCanceledException`. `SmtpMailSender` gegen einen geschlossenen lokalen Port wirft `TransientMailException`.
- [ ] **Step 2: Implementierung.**
```csharp
public static bool IsTransient(Exception e) => e switch
{
    SmtpCommandException command => (int)command.StatusCode is >= 400 and < 500,
    SocketException or IOException or TimeoutException or SslHandshakeException or ProtocolException => true,
    _ => false,
};
```
`SmtpMailSender`: Verbinden, Senden und Trennen in `try { … } catch (Exception e) when (MailFailures.IsTransient(e)) { throw new TransientMailException(e); }`. `Program.cs`: `OnException<TransientMailException>()` mit den bisherigen Wartezeiten **statt** `OnException<SocketException>()`. So wiederholt die Regel nur Mailfehler.
- [ ] **Step 3: Probe** mit angehaltenem Mailpit: Wiederholungen und der endgültige Fehler stehen im Log, **ohne** Adresse, Link oder Token. Danach Mailpit starten.
- [ ] **Step 4:** Tests grün. **Commit** `fix(mail): retry transient delivery failures`

---

### Task 6: L5 – Hostnamen und Data-Protection-Schlüssel

**Files:** Create: `src/Api/Security/ProductionSettings.cs`; Modify: `src/Api/{Program.cs,appsettings.json}` (Datei anlegen, falls nur `appsettings.Development.json` existiert), `src/Infrastructure/DependencyInjection.cs`, README, Checkliste; Test: neu `Tests/Api.Tests/ProductionSettingsTests.cs`

**Interfaces:** `public static void ProductionSettings.Ensure(IConfiguration configuration)`, aufgerufen nur außerhalb von Development. Konfiguration `DataProtection:KeysPath`.

- [ ] **Step 1: Rote Tests.** `Ensure` wirft bei fehlendem oder leerem `AllowedHosts`, bei `*` (auch als Teil einer Liste) und ohne `DataProtection:KeysPath`; mit beidem nicht. Api-Test: Anfrage mit Host `fremd.example` → 400.
- [ ] **Step 2: Implementierung.** `appsettings.json`: `"AllowedHosts": "localhost"`. Ist `DataProtection:KeysPath` gesetzt: `.PersistKeysToFileSystem(new DirectoryInfo(path))`. Checkliste: Das Verzeichnis muss dauerhaft, für alle Instanzen gemeinsam und zugriffsgeschützt sein; die Verschlüsselung der Schlüsseldateien (Zertifikat oder Schlüsselspeicher) bleibt ein offener Produktivpunkt.
- [ ] **Step 3:** Tests und `aspire start` (Anmeldung über `https://localhost:4200` geht; der Dev-Proxy reicht `Host: localhost:4200` durch). **Commit** `fix(security): require allowed hosts and a key store outside development`

---

### Task 7: L2 – Zeitunterschied bei parallelen Anmeldungen

**Files:** Modify (nur falls messbar): `src/Application/Abstractions/ICredentialService.cs`, `src/Infrastructure/Identity/CredentialService.cs`, `SignInWithPassword.cs`; Test: `Tests/Application.Tests/SignInTests.cs`

- [ ] **Step 1: Messen** (Wegwerfprogramm im Scratchpad, Wegwerf-Volume, Rate Limit erhöht): je 20 Runden mit 15 gleichzeitigen falschen Anmeldungen für eine vorhandene (vor jeder Runde entsperrte) und eine unbekannte Adresse, abwechselnd. Gemessen wird die Dauer bis zur letzten Antwort; Median und Verhältnis notieren.
- [ ] **Step 2: Entscheidung.** Verhältnis höchstens 1,5: nichts ändern, Messung im Review-Bericht notieren, Task endet. Sonst weiter.
- [ ] **Step 3: Roter Test und Implementierung.** `Task<T> ICredentialService.ExclusiveByNameAsync<T>(string name, Func<Task<T>> action)`: Transaktion mit `SELECT pg_advisory_xact_lock(hashtextextended({name}, 0))`. Bei gültiger, aber unbekannter Adresse läuft `SpendPasswordHashTime` darin (Name: Adresse in Großbuchstaben). Application-Test: Der Fake zeigt, dass die Prüfung unter der Sperre mit diesem Namen lief.
- [ ] **Step 4: Erneut messen.** Ergebnis ehrlich notieren; ein verbleibender Unterschied (Datenbankzugriffe nur bei vorhandenen Konten) bleibt als Restrisiko stehen. **Commit** `fix(auth): serialize sign-in attempts for unknown addresses too`

---

### Task 8: Startbundle unter 500 kB

**Ausgangswert:** 715 kB, davon ca. 412 kB CSS, weil `styles.scss` ganz Bootstrap einbindet.

**Files:** Modify: `src/web/src/styles.scss`

- [ ] **Step 1:** Vorher-Screenshots aller Seiten (hell, dunkel, 320 px und breit) im Scratchpad. Verwendete Klassen aus den Templates sammeln.
- [ ] **Step 2:** Statt `bootstrap/scss/bootstrap.scss` nur die benötigten Module aus `node_modules/bootstrap/scss/` einbinden (Grundlagen, Layout, Forms, Buttons, Alert, Dialog, Tabelle, Navigation, benutzte Utilities).
- [ ] **Step 3:** Prüfen: `npm run build:web` ohne Budget-Warnung; E2E mit axe grün; Nachher-Screenshots ohne sichtbare Unterschiede. Ist das Budget nur mit sichtbaren Änderungen erreichbar, **zurücksetzen** und berichten; das Budget nicht anheben. **Commit** `perf(web): include only the used bootstrap modules`

---

### Task 9: Verifikation, manuelle Prüfungen, Doku

**Files:** Create: `docs/manual-tests.md`; Modify: `docs/security/{review-2026-11.md,production-checklist.md}`, `README.md`, `docs/adr/0005-rollen-und-starke-anmeldung.md`, `.claude/skills/sec-agent/SKILL.md`, dieser Plan

- [ ] **Step 1:** `dotnet test --solution App.slnx` dreimal und `npm run test:web && npm run build:web` → grün.
- [ ] **Step 2: Oberfläche im Browser** (nur Testkonten auf localhost, Wegwerf-Volume): die in Stufe 8 nur per Test geprüften Hinweise und Fehlermeldungen der Benutzerverwaltung, DE und EN.
- [ ] **Step 3: Checkliste** `docs/manual-tests.md`, je Punkt Schritte, erwartetes Ergebnis, Feld für das Ergebnis: Passkey anlegen und anmelden mit Touch ID (Safari und Chrome) und mit einem Telefon bzw. Sicherheitsschlüssel; 2FA mit einer Authenticator-App einrichten und anmelden; Registrierung, Anmeldung, Profil und Benutzerverwaltung mit VoiceOver.
- [ ] **Step 4:** Review-Bericht (Status L1–L5 mit Belegen, der Fehler in der Mail aus Stufe 8, Endpoint-Tabelle), übrige Doku, Ergebnisse unten in diesem Plan. **Commit** `docs: record stage 9 results`

## Was danach offen bleibt
- Ein untergeschobener Faktor wird nicht erkannt; wer ihn besitzt, kann sich anmelden, bis er entfernt, das Konto gesperrt oder die Rolle entzogen ist.
- Offene Mails gehen bei einem Neustart verloren (entschieden: keine Outbox).
- Mailgrenze und Rate Limit gelten je Instanz. Wer die Mailgrenze ausschöpft, verzögert weitere Nachrichten an dieses Konto um bis zu 15 Minuten.
- Data-Protection-Schlüssel liegen unverschlüsselt im konfigurierten Verzeichnis.
- Manuelle Prüfungen führt eine Person aus; die Spec wird erst nach Abnahme archiviert.

---

## Ergebnisse (2026-11-26)

**Stand:** 414 .NET-Tests dreimal in Folge grün, 136 Angular-Tests grün, `dotnet build` ohne Warnungen, Startbundle 420 kB ohne Budget-Warnung (vorher 715 kB).

| Task | Ergebnis |
|---|---|
| 1 Mailtexte, erster Administrator | umgesetzt; Gegenprobe ohne Versand: neues Scenario rot |
| 2 Passkey-401 | rot nachgestellt, Ursache an den `Set-Cookie`-Headern belegt (`__Host-2fa` gelöscht), behoben |
| 3 L1 | umgesetzt; vor der Änderung rot |
| 4 L3 | umgesetzt; Paralleltest ohne `lock` 8 von 8 Läufen rot |
| 5 L4 | umgesetzt, mit Nachtrag (schweigender Server) |
| 6 L5 | umgesetzt |
| 7 L2 | **nicht behoben**, nur gemessen (Review-Bericht) |
| 8 Startbundle | umgesetzt; Bildvergleich ohne sichtbare Unterschiede |
| 9 Verifikation, Doku | erledigt |

**Abweichungen:**
- Task 1, Schritt 1: kein neues Scenario. „Passwort allein ändert keine Anmeldeverfahren“ belegt das Verhalten bereits.
- Task 4: Der Paralleltest erkannte die fehlende Sperre mit 50 Durchgängen nur in 3 von 5 Läufen; jetzt 2000 Durchgänge.
- Task 5: Die Probe mit angehaltenem Mailpit zeigte **keine** Wiederholung, weil der Aspire-Proxy die Verbindung annimmt und schweigt. Ergänzt: eigene Frist je Versuch, keine Wiederholung nach erfolgreichem Senden. Danach vier Versuche, dann Fehlerqueue; Log ohne Adresse, Link, Token und Passwort.
- Task 7: Die Schwelle von 1,5 im Plan war falsch gewählt: Bei 1,42 und 1,47 war die vorhandene Adresse in 20 von 20 Runden langsamer. Freigegeben war „beheben, wenn messbar“, deshalb wurde der geplante Fix gebaut. Er drehte den Unterschied um (0,50) und wurde zurückgenommen. Eine Angleichung braucht eine Entscheidung.
- Task 8: Ganze Module reichten nicht (625 kB). Nötig waren einzelne Teildateien und eine Auswahl der Utility-Gruppen. Verglichen wurden Screenshots vorher (zwei Läufe, für das Bildrauschen) und nachher, hell und dunkel, 1280 und 320 px. Abweichungen lagen in zufälligen Inhalten, im Weichzeichner hinter Dialogen oder in einzelnen Pixeln.
- Task 9, Schritt 2: Die drei Hinweise wurden auf Deutsch im Browser-Bereich geprüft. Nachdem dieser geschlossen wurde, folgten alle Hinweise und die 409-Meldungen in DE und EN in headless Chrome mit einem temporären Test.
