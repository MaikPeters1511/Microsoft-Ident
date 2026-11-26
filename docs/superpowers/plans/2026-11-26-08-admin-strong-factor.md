# Administratoren nur mit zweitem Faktor (Review M3) – Implementierungsplan (Stufe 8)

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Kein Konto wird oder bleibt auf regulärem Weg Administrator ohne Passkey oder 2FA; bei der Beförderung werden Sitzungen beendet und die vorhandenen Faktoren sichtbar.

**Architecture:** Die Regeln stehen in der Domain (`AdministrationRules`, `FactorProtection`). Jede Prüfung und Änderung läuft unter derselben Zeilensperre des Kontos (`ICredentialService.ExclusiveAsync` bzw. `IAdministrationStore.ExclusiveAsync`), damit Beförderung, Löschen eines Passkeys und Deaktivieren der 2FA sich nicht überholen. Der erste Administrator entsteht nur noch beim Start.

**Tech Stack:** unverändert; **keine neuen Pakete, keine Downloads.**

**Spec:** `UserStories/account-authentication.openspec.md` (MODIFIED „Rollen“, „Administrative Aktionen“, „Schutz der Anmeldeverfahren von Administratoren“). Befund: `docs/security/review-2026-11.md`, M3.

## Global Constraints
- Branch `feature/account-authentication`; nicht pushen, nicht mergen. Conventional Commits mit `Co-Authored-By: Claude Sonnet 5.5 <noreply@anthropic.com>`. Commit nur nach grünem Lauf (`&&`).
- Test vor Implementierung, jeden neuen Test zuerst rot sehen. Alle Tests in `Tests/`. Texte DE und EN.
- Fehlercodes exakt: `admin.no_strong_factor`, `admin.target_last_factor`, `admin.last_factor` (jeweils HTTP 409).
- Zweiter Faktor = mindestens ein Passkey **oder** aktive 2FA.
- Mails nennen von Passkeys nur Anzahl und Datum, **nie** den frei wählbaren Namen.

## Die Regeln
| | Regel |
|---|---|
| A | Die Rolle wird nur an ein Konto mit zweitem Faktor vergeben. |
| B | Ein Administrator kann seinen letzten Faktor nicht entfernen (letzten Passkey ohne 2FA löschen; 2FA ohne Passkey deaktivieren). |
| C | Mit der Vergabe enden alle Sitzungen des Kontos; die Nachricht nennt die vorhandenen Faktoren und fordert zur Prüfung auf. |
| D | Die 2FA eines Administrators ohne Passkey kann nicht zurückgesetzt werden; vorher wird die Rolle entzogen. |
| E | Der erste Administrator braucht ebenfalls einen Faktor. Er wird **nur beim Start** bestimmt, nicht mehr bei Bestätigung oder Passwort-Reset. |

## Was danach offen bleibt
- Ein **vorher** untergeschobener fremder Passkey oder fremde 2FA wird nicht erkannt. C macht ihn sichtbar; bis er entfernt ist, kann er benutzt werden.
- Wer vor dem ersten Start mit Faktor das Passwort der konfigurierten Adresse kennt, kann selbst einen Faktor anlegen. Der Betreiber prüft vor dem Neustart die Faktoren.
- Bereits bestehende Administratoren ohne Faktor bleiben unverändert (es gibt keinen produktiven Bestand). Das lokale Testkonto `browsertest@example.test` ist ein solcher; lokales Volume zurücksetzen oder 2FA einrichten.
- Wechsel der Authenticator-App als Administrator ohne Passkey: erst Passkey hinzufügen, dann 2FA deaktivieren und neu einrichten.

---

### Task 1: Spec und Domain-Regeln

**Files:** Modify: Spec, `src/Domain/Accounts/{AdministrationRules,FactorProtection}.cs`, `Tests/Domain.Tests/AdministrationRuleTests.cs`

**Interfaces:** `AdminTarget(bool Confirmed, bool IsAdministrator, bool Blocked, bool TwoFactorEnabled, bool LockedOut, bool HasPasskey = false)`; `AdminDecision` zusätzlich `NoStrongFactor`, `TargetLastFactor`; `FactorProtection.WouldRemoveLastFactor(bool isAdministrator, int passkeysAfter, bool twoFactorAfter)`.

- [ ] **Step 1: Spec.** In „Rollen“ den Satz zum ersten Administrator ersetzen durch: „Der erste Administrator MUST per Konfiguration über seine E-Mail-Adresse bestimmt werden. Die Rolle wird beim Start der Anwendung vergeben, nur an ein bestätigtes, nicht gesperrtes Konto mit Passkey oder 2FA und nur, solange kein Administrator existiert.“ Scenario „Ersten Administrator bestimmen“ ersetzen:
```markdown
##### Scenario: Ersten Administrator bestimmen
- **GIVEN** es gibt keinen Administrator, und das konfigurierte Konto ist bestätigt und hat einen zweiten Faktor
- **WHEN** die Anwendung startet
- **THEN** erhält es die Rolle Administrator

##### Scenario: Erster Administrator ohne zweiten Faktor
- **GIVEN** das konfigurierte Konto ist bestätigt, hat aber weder Passkey noch 2FA
- **WHEN** die Anwendung startet
- **THEN** erhält es die Rolle nicht
```
Bei „Konfiguration nach der Ersteinrichtung“ die WHEN-Zeile ändern zu: „die Anwendung mit einem anderen, vollständig eingerichteten Konto unter der konfigurierten Adresse startet“. In „Administrative Aktionen“ ergänzen: „Die Rolle Administrator MUST nur an Konten mit Passkey oder 2FA vergeben werden. Mit der Vergabe MUST alle Sitzungen des Kontos enden, und die Nachricht MUST die vorhandenen Anmeldeverfahren nennen. Die 2FA eines Administrators ohne Passkey MUST NOT zurückgesetzt werden.“ mit Scenarios:
```markdown
##### Scenario: Rolle ohne zweiten Faktor
- **GIVEN** ein bestätigtes Konto ohne Passkey und ohne 2FA
- **WHEN** ein Administrator ihm die Rolle geben will
- **THEN** wird dies mit Begründung abgelehnt

##### Scenario: Beförderung beendet Sitzungen
- **GIVEN** ein angemeldetes Konto mit Passkey
- **WHEN** es die Rolle Administrator erhält
- **THEN** enden seine Sitzungen
- **AND** die Nachricht nennt seine Anmeldeverfahren

##### Scenario: 2FA eines Administrators ohne Passkey zurücksetzen
- **GIVEN** ein anderer Administrator mit 2FA und ohne Passkey
- **WHEN** ein Administrator dessen 2FA zurücksetzen will
- **THEN** wird dies abgelehnt, bis die Rolle entzogen ist
```
In „Schutz der Anmeldeverfahren von Administratoren“ ergänzen: „Ein Administrator MUST NOT seinen letzten Passkey ohne aktive 2FA löschen oder seine 2FA ohne vorhandenen Passkey deaktivieren, auch nicht bei gleichzeitigen Anfragen.“
```markdown
##### Scenario: Letzter zweiter Faktor eines Administrators
- **GIVEN** ein stark angemeldeter Administrator mit genau einem Faktor
- **WHEN** er diesen entfernen will
- **THEN** wird dies mit Begründung abgelehnt
```
Änderungsprotokoll: `2026-11-26 (Review M3, vom Product Owner freigegeben)` mit *MODIFIED* der drei Requirements.

- [ ] **Step 2: Failing Tests** in `AdministrationRuleTests` (`Plain` erhält im Konstruktoraufruf `HasPasskey: true`, damit die vorhandenen Fälle weiter gelten):
```csharp
    [Test]
    public async Task AdministratorRole_RequiresASecondFactor()
    {
        var bare = Plain with { HasPasskey = false, TwoFactorEnabled = false };

        await Assert.That(AdministrationRules.Decide(AdminAction.GrantAdministrator, bare, self: false))
            .IsEqualTo(AdminDecision.NoStrongFactor);
        await Assert.That(AdministrationRules.Decide(
            AdminAction.GrantAdministrator, bare with { TwoFactorEnabled = true }, self: false))
            .IsEqualTo(AdminDecision.Apply);
    }

    [Test]
    [Arguments(false, AdminDecision.TargetLastFactor)]
    [Arguments(true, AdminDecision.Apply)]
    public async Task TwoFactorOfAnAdministrator_IsOnlyResetWhileAPasskeyRemains(bool passkey, AdminDecision expected)
    {
        var admin = Plain with { IsAdministrator = true, TwoFactorEnabled = true, HasPasskey = passkey };

        await Assert.That(AdministrationRules.Decide(AdminAction.ResetTwoFactor, admin, self: false))
            .IsEqualTo(expected);
    }

    [Test]
    [Arguments(true, 0, false, true)]
    [Arguments(true, 1, false, false)]
    [Arguments(true, 0, true, false)]
    [Arguments(false, 0, false, false)]
    public async Task AdministratorsKeepASecondFactor(bool administrator, int passkeys, bool twoFactor, bool refused) =>
        await Assert.That(FactorProtection.WouldRemoveLastFactor(administrator, passkeys, twoFactor)).IsEqualTo(refused);
```
- [ ] **Step 3:** rot sehen, dann implementieren. In `Decide` die Zweige so ordnen:
```csharp
        AdminAction.GrantAdministrator when !target.Confirmed => AdminDecision.Unconfirmed,
        AdminAction.GrantAdministrator when target.IsAdministrator => AdminDecision.Unchanged,
        AdminAction.GrantAdministrator when !(target.TwoFactorEnabled || target.HasPasskey) => AdminDecision.NoStrongFactor,
        AdminAction.GrantAdministrator => AdminDecision.Apply,
```
und vor dem bisherigen `ResetTwoFactor`-Zweig (nach dem Selbst-Zweig):
```csharp
        AdminAction.ResetTwoFactor when target is { IsAdministrator: true, TwoFactorEnabled: true, HasPasskey: false } =>
            AdminDecision.TargetLastFactor,
```
`FactorProtection`:
```csharp
    public static bool WouldRemoveLastFactor(bool isAdministrator, int passkeysAfter, bool twoFactorAfter) =>
        isAdministrator && passkeysAfter == 0 && !twoFactorAfter;
```
- [ ] **Step 4:** Domain-Tests grün (der Abdeckungstest ist bis Task 3 rot; nur die übrigen müssen grün sein). **Noch kein Commit**; Task 1–3 bilden zusammen den ersten grünen Stand.

---

### Task 2: Use Cases

**Files:** Modify: `Features/Passkeys/ManagePasskeys.cs`, `Features/TwoFactor/DisableTwoFactor.cs`, `Features/Administration/{ChangeAccount,InitialAdministrator}.cs`, `Features/Mail/{AccountMail,MailTexts}.cs`, `Tests/Application.Tests/{FakeAdministration,AdministrationTests,PasskeyTests,SecondFactorTests}.cs`

**Interfaces:**
- `enum RemovePasskeyStatus { Removed, NotFound, LastFactor }`; `enum DisableTwoFactorStatus { Disabled, NotEnabled, LastFactor }`
- `RemovePasskeyHandler.Handle(RemovePasskey, IAccountDirectory, ICredentialService, IAdministrationStore, IPasskeyService, IMailOutbox)`
- `DisableTwoFactorHandler.Handle(DisableTwoFactor, IAccountDirectory, ICredentialService, IAdministrationStore, ISecondFactorService, IMailOutbox)`
- `ChangeAccountStatus` zusätzlich `NoStrongFactor`, `TargetLastFactor`; `ChangeAccountHandler.Handle` zusätzlich `IPasskeyService passkeys`
- `record SignInFactors(IReadOnlyList<DateTimeOffset> PasskeysAdded, bool TwoFactor)`; `AccountMail(..., string? Link, SignInFactors? Factors = null)`

- [ ] **Step 1: Failing Tests.** `FakeAdministration.Account` erhält `public int Passkeys = 1;` (`FindAsync` liefert diesen Wert als `PasskeyCount`). In `AdministrationTests`:
```csharp
    [Test]
    public async Task Grant_WithoutSecondFactor_IsRefused()
    {
        _store.Accounts[Target].Passkeys = 0;

        await Assert.That(await ChangeAsync(AdminAction.GrantAdministrator))
            .IsEqualTo(ChangeAccountStatus.NoStrongFactor);

        await Assert.That(_store.Accounts[Target].IsAdministrator).IsFalse();
        await Assert.That(_outbox.Sent).IsEmpty();
    }

    [Test]
    public async Task GrantMail_NamesTheExistingSignInMethods()
    {
        _passkeys.Seed("Beliebiger Name");

        await ChangeAsync(AdminAction.GrantAdministrator);

        var mail = _outbox.Sent.Single();
        await Assert.That(mail.Factors!.PasskeysAdded.Count).IsEqualTo(1);
        var (_, body) = MailTexts.Render(mail);
        await Assert.That(body).Contains("Passkeys: 1");
        await Assert.That(body).DoesNotContain("Beliebiger Name");
    }

    [Test]
    public async Task InitialAdministrator_NeedsASecondFactor()
    {
        _store.Accounts[Admin].IsAdministrator = false;
        _store.Accounts[Target].Passkeys = 0;

        await EnsureAsync(Target);

        await Assert.That(_store.Accounts[Target].IsAdministrator).IsFalse();
        await Assert.That(_store.Records).IsEmpty();
    }
```
(`_passkeys` ist ein neues Feld `FakePasskeys`, das `ChangeAsync` übergibt.) In `PasskeyTests` und `SecondFactorTests` je zwei Fälle: Administrator mit genau diesem einen Faktor → `LastFactor`, nichts verändert, keine Mail; Administrator mit zweitem Faktor → entfernt. Dazu: fremde oder unbekannte Passkey-ID bei einem Administrator mit einem Passkey → `NotFound` (nicht `LastFactor`). Parallelfall in `PasskeyTests`: Administrator mit genau einem Passkey und aktiver 2FA, `RemovePasskey` und `DisableTwoFactor` gleichzeitig mit `Task.WhenAll` → genau einer liefert `LastFactor`. Dafür spiegeln die Fakes ihren Zustand in `FakeAdministration` (`FakePasskeys.RemoveAsync` und `FakeSecondFactor.DisableAsync` erhalten dazu eine optionale `Action OnChanged`).
- [ ] **Step 2:** rot sehen.
- [ ] **Step 3: Implementierung.**
```csharp
public static class RemovePasskeyHandler
{
    public static async Task<RemovePasskeyStatus> Handle(RemovePasskey command, IAccountDirectory accounts,
        ICredentialService credentials, IAdministrationStore administration, IPasskeyService passkeys, IMailOutbox outbox)
    {
        if (string.IsNullOrEmpty(command.PasskeyId)
            || await accounts.FindByIdAsync(command.AccountId) is not { } account)
            return RemovePasskeyStatus.NotFound;

        // Prüfen und Entfernen unter der Kontosperre: Sonst nähmen zwei parallele Anfragen beide Faktoren weg.
        var status = await credentials.ExclusiveAsync(account, async () =>
        {
            var existing = await passkeys.ListAsync(account.Id);
            if (existing.All(p => p.Id != command.PasskeyId)) return RemovePasskeyStatus.NotFound;
            var details = await administration.FindAsync(account.Id)
                ?? throw new InvalidOperationException("Konto nicht gefunden.");
            if (FactorProtection.WouldRemoveLastFactor(details.Roles.Contains(AccountRoles.Administrator),
                    existing.Count - 1, details.TwoFactorEnabled))
                return RemovePasskeyStatus.LastFactor;
            return await passkeys.RemoveAsync(account.Id, command.PasskeyId!)
                ? RemovePasskeyStatus.Removed
                : RemovePasskeyStatus.NotFound;
        });
        if (status == RemovePasskeyStatus.Removed)
            await outbox.QueueAsync(new(AccountMailKind.PasskeyRemoved, account.Email, account.Language.Code, null));
        return status;
    }
}
```
```csharp
public static class DisableTwoFactorHandler
{
    public static async Task<DisableTwoFactorStatus> Handle(DisableTwoFactor command, IAccountDirectory accounts,
        ICredentialService credentials, IAdministrationStore administration, ISecondFactorService factor, IMailOutbox outbox)
    {
        if (await accounts.FindByIdAsync(command.AccountId) is not { } account)
            return DisableTwoFactorStatus.NotEnabled;

        var status = await credentials.ExclusiveAsync(account, async () =>
        {
            var details = await administration.FindAsync(account.Id)
                ?? throw new InvalidOperationException("Konto nicht gefunden.");
            if (!details.TwoFactorEnabled) return DisableTwoFactorStatus.NotEnabled;
            if (FactorProtection.WouldRemoveLastFactor(details.Roles.Contains(AccountRoles.Administrator),
                    details.PasskeyCount, twoFactorAfter: false))
                return DisableTwoFactorStatus.LastFactor;
            await factor.DisableAsync(account.Id);
            return DisableTwoFactorStatus.Disabled;
        });
        if (status == DisableTwoFactorStatus.Disabled)
            await outbox.QueueAsync(new(AccountMailKind.TwoFactorDisabled, account.Email, account.Language.Code, null));
        return status;
    }
}
```
`ChangeAccount`: `AdminTarget(..., HasPasskey: target.PasskeyCount > 0)`; die beiden neuen Entscheidungen auf die gleichnamigen Status abbilden. Nach der Transaktion bei `GrantAdministrator`:
```csharp
        var factors = command.Action == AdminAction.GrantAdministrator
            ? new SignInFactors([.. (await passkeys.ListAsync(account.Id)).Select(p => p.CreatedAt)], account.TwoFactorEnabled)
            : null;
```
und `factors` an `AccountMail` übergeben (`account` wird nach der Transaktion gelesen).

`EnsureInitialAdministratorHandler`, in der Sperre nach `HasAdministratorAsync`:
```csharp
            // Ohne zweiten Faktor könnte das Passwort allein ihn zum starken Administrator machen.
            if (await store.FindAsync(account.Id) is not { } details
                || !(details.TwoFactorEnabled || details.PasskeyCount > 0))
                return false;
```
`MailTexts`: an beide `AdministratorGranted`-Texte anhängen (Datum `yyyy-MM-dd`, `CultureInfo.InvariantCulture`):
- DE: `\n\nAnmeldeverfahren deines Kontos:\nPasskeys: {Anzahl} (hinzugefügt am {Daten, durch Komma getrennt oder "–"})\n2FA per Authenticator-App: {aktiv|nicht aktiv}\n\nDu wurdest abgemeldet. Prüfe nach der Anmeldung diese Verfahren. Kennst du eines nicht, entferne es, ändere dein Passwort und melde dich bei einer anderen Person mit Administratorrolle.`
- EN: `\n\nSign-in methods of your account:\nPasskeys: {count} (added on {dates or "–"})\n2FA with an authenticator app: {on|off}\n\nYou have been signed out. After signing in, check these methods. If you do not recognize one, remove it, change your password and contact another administrator.`
- [ ] **Step 4:** Application-Tests grün.

---

### Task 3: Persistenz, API, Scenarios

**Files:** Modify: `IAdministrationStore.cs` (Doku), `AdministrationStore.cs`, `Api/Program.cs`, `Api/Endpoints/{Passkey,TwoFactor,Admin,Registration,Recovery}Endpoints.cs`, `Tests/Api.Tests/OpenApiTests.cs`, `Tests/Specs/Support/{AdminFixture,ExclusiveAppHost}.cs`, `Tests/Specs/Features/{Rollen,AdminAktionen,AdminFaktorschutz}.feature`, `Tests/Specs/Steps/{AdminSteps,FactorProtectionSteps}.cs`, `Tests/spec-coverage.md`, `Tests/E2E/{AdminFlowTests,AccessibilityTests}.cs`

- [ ] **Step 1: Machbarkeitsprobe Neustart.** In `ExclusiveAppHost`:
```csharp
    /// <summary>Startet die API neu. Nur aufrufen, solange keine anderen Tests laufen.</summary>
    public async Task RestartApiAsync()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(2));
        var result = await Application.Services.GetRequiredService<ResourceCommandService>()
            .ExecuteCommandAsync("api", KnownResourceCommands.RestartCommand, timeout.Token);
        if (!result.Success) throw new InvalidOperationException($"Neustart der API fehlgeschlagen: {result}");
        await Application.ResourceNotifications.WaitForResourceHealthyAsync("api", timeout.Token);
    }
```
`WaitForResourceHealthyAsync` kann den alten Zustand melden. Maßgeblich ist deshalb die beobachtbare Wirkung: Nach dem Neustart bis zu 60 s lang mit Passkey anmelden und `/api/auth/me` lesen, bis `Administrator` erscheint. **Abbruchbedingung:** Lässt sich die API so nicht verlässlich neu starten, anhalten und fragen (Alternative: die Rolle im Test direkt in die Datenbank schreiben und den Startweg nur per Application-Test und von Hand prüfen).
- [ ] **Step 2: Failing Specs.** `AdminFixture.CreateInitialAsync`: Konto bestätigen, Passkey hinzufügen, API neu starten, stark anmelden. Aufbau **vor allen Scenarios**: in `AppUnderTest` (Specs)
```csharp
    // Der erste Administrator braucht einen Neustart; danach erst dürfen Scenarios parallel laufen.
    [BeforeTestRun]
    public static Task PrepareAdministratorAsync() => AdminFixture.InitialAsync();
```
und entsprechend `[Before(TestSession)]` in E2E (dort `StrongAdmin`). `NewAdministratorAsync` meldet sich **nach** der Beförderung erneut stark an. Neue Scenarios in `AdminAktionen.feature` und `AdminFaktorschutz.feature` mit den Namen aus Task 1:
```gherkin
  Scenario: Rolle ohne zweiten Faktor
    Given ein Administrator und ein bestätigtes Zielkonto
    When er dem Zielkonto ohne zweiten Faktor die Rolle geben will
    Then wird die Aktion mit dem Grund "admin.no_strong_factor" abgelehnt

  Scenario: Beförderung beendet Sitzungen
    Given ein Administrator und ein angemeldetes Zielkonto mit Passkey
    When er dem Zielkonto die Administratorrolle gibt
    Then endet die Sitzung des Zielkontos
    And die Beförderungsnachricht nennt 1 Passkey und keine 2FA

  Scenario: 2FA eines Administrators ohne Passkey zurücksetzen
    Given ein Administrator und ein anderer Administrator nur mit 2FA
    When er dessen 2FA zurücksetzen will
    Then wird die Aktion mit dem Grund "admin.target_last_factor" abgelehnt
    And nach dem Entzug der Rolle gelingt das Zurücksetzen
```
```gherkin
  Scenario: Letzter zweiter Faktor eines Administrators
    Given ein stark angemeldeter Administrator mit genau einem Passkey
    When er diesen Passkey löschen will
    Then wird dies wegen des letzten Faktors abgelehnt
    And er besitzt weiterhin genau einen Passkey ohne 2FA
```
Der Schritt „er besitzt weiterhin genau einen Passkey ohne 2FA“ existiert bereits in `FactorProtectionSteps`; das neue Scenario nutzt ihn mit, deshalb kommen seine neuen Schritte in dieselbe Klasse. „Rolle vergeben“ erhält als Given „ein Administrator und ein bestätigtes Zielkonto mit Passkey“. In `Rollen.feature` das Scenario „Ersten Administrator bestimmen“ auf den Neustart-Aufbau beziehen. „Erster Administrator ohne zweiten Faktor“ kommt mit `InitialAdministrator_NeedsASecondFactor` nach `Tests/spec-coverage.md`. Den Parallelfall zusätzlich gegen die echte Datenbank: Administrator mit einem Passkey und 2FA, Token vorab holen (`PauseAfterToken`), Löschen und Deaktivieren gleichzeitig, 5 Konten → je genau eine Ablehnung.
- [ ] **Step 3: API.** `AdministrationStore.GrantAdministratorAsync` nach `AddToRoleAsync`:
```csharp
        // Beendet alle Sitzungen: Auch eine vor der Beförderung begonnene darf nicht weiterlaufen.
        Ensure(await users.UpdateSecurityStampAsync(user));
```
`DELETE passkeys/{id}`: `Removed` → 204, `NotFound` → 404, `LastFactor` → 409 `admin.last_factor`. `two-factor/disable`: `Disabled` → `RefreshAsync` und 204, `NotEnabled` → 409 ohne Code, `LastFactor` → 409 `admin.last_factor`. `AdminEndpoints`: neue Status → 409 mit `admin.no_strong_factor` bzw. `admin.target_last_factor`. In `RegistrationEndpoints` und `RecoveryEndpoints` die Aufrufe von `EnsureInitialAdministrator` samt `using` entfernen. `OpenApiTests`: `DELETE /api/auth/passkeys/{id} 204,400,401,403,404,409`; am Endpoint `.ProducesProblem(409)` ergänzen.
- [ ] **Step 4:** `dotnet test --solution App.slnx` **dreimal** grün.
- [ ] **Step 5: Gegentests** (je Rot sehen, zurücknehmen): `ExclusiveAsync` in `RemovePasskeyHandler` und `DisableTwoFactorHandler` durch direkten Aufruf ersetzen → Parallelfall rot (bleibt er grün, die Anfragen besser ausrichten, wie in Stufe 6); Stamp-Änderung bei der Vergabe entfernen; Faktorprüfung im Bootstrap entfernen.
- [ ] **Step 6: Commit** `fix(admin): require a second factor for every administrator`

---

### Task 4: Oberfläche

**Files:** Modify: `features/admin/{user-detail.page.ts,user-detail.page.html,admin-errors.ts}`, `core/{error-keys,passkey.service}.ts`, `public/i18n/{de,en}.json`, `Tests/web/{admin-user-detail,passkeys.section,profile.page}.spec.ts`

- [ ] **Step 1: Failing Tests:** (1) Detail eines Kontos ohne 2FA und mit `passkeyCount: 0`: keine Aktion `grant`, sichtbarer Hinweis `admin.hints.needsFactor`. (2) Administrator mit 2FA und `passkeyCount: 0` (nicht man selbst): keine Aktion `resetTwoFactor`, Hinweis `admin.hints.revokeFirst`. (3) Passkey löschen mit Antwort 409 `admin.last_factor`: Meldung enthält „letzten zweiten Faktor“, **nicht** „Höchstzahl“. (4) dasselbe beim Deaktivieren der 2FA. (5) Admin-Aktion mit 409 `admin.no_strong_factor` bzw. `admin.target_last_factor` zeigt die passende Meldung.
- [ ] **Step 2: Implementierung.** In `actions`: `const hasFactor = account.twoFactorEnabled || account.passkeyCount > 0;` → `['grant', !isAdministrator && account.confirmed && hasFactor]` und `['resetTwoFactor', account.twoFactorEnabled && !self && !(isAdministrator && account.passkeyCount === 0)]`. Hinweise als `computed` unter den Aktionen (`<p>`). `errorKeys`: `if (error.status === 409 && error.error?.code === 'admin.last_factor') return ['errors.admin.lastFactor'];`. `passkeyErrorKeys`: `409` nur dann als `passkeys.limit`, wenn `error.error?.code !== 'admin.last_factor'`. `admin-errors.ts`: zwei Einträge in `conflicts`.

| Schlüssel | DE | EN |
|---|---|---|
| `errors.admin.lastFactor` | Als Administrator kannst du deinen letzten zweiten Faktor nicht entfernen. Richte zuerst einen weiteren ein. | As an administrator you cannot remove your last second factor. Set up another one first. |
| `admin.errors.noStrongFactor` | Das Konto braucht zuerst einen Passkey oder 2FA. | The account needs a passkey or 2FA first. |
| `admin.errors.targetLastFactor` | Entziehe zuerst die Administratorrolle: Das Konto hätte sonst keinen zweiten Faktor mehr. | Remove the administrator role first: otherwise the account would have no second factor left. |
| `admin.hints.needsFactor` | Zum Administrator kann das Konto erst werden, wenn es einen Passkey oder 2FA hat. | The account can become an administrator once it has a passkey or 2FA. |
| `admin.hints.revokeFirst` | Für das Zurücksetzen der 2FA zuerst die Administratorrolle entziehen. | To reset 2FA, remove the administrator role first. |

`admin.warnings.grant` ergänzen um „Alle Sitzungen des Kontos enden.“ / “All sessions of the account end.”. Der Regeltest für Übersetzungen erhält den neuen Präfix nur, falls Schlüssel zusammengesetzt werden.
- [ ] **Step 3:** `npm run test:web && npm run build:web && dotnet test --solution App.slnx` → grün. **Commit** `feat(web): explain the second factor rules for administrators`

---

### Task 5: Verifikation und Doku

- [ ] **Step 1: Angriffsprobe** gegen `aspire run` mit Wegwerfkonten, beide Fälle aus der Erklärung: (a) ein Konto ohne zweiten Faktor lässt sich nicht befördern; (b) ein vorher angelegter Passkey erscheint in der Beförderungsnachricht, alte Sitzungen enden. API-Log nach Passwörtern durchsuchen.
- [ ] **Step 2:** Erster Administrator von Hand: konfigurierte Adresse registrieren, bestätigen → keine Rolle; 2FA einrichten → keine Rolle; Neustart → Rolle. Dafür `Admin__InitialEmail` nur als Environment Variable des Laufs und ein frisches Wegwerf-Volume bzw. `--Persistence:UseVolume=false`, **das vorhandene lokale Volume nicht löschen.**
- [ ] **Step 3:** README (Ersteinrichtung: registrieren, bestätigen, Faktor einrichten, **Faktoren prüfen**, neu starten, neu anmelden), ADR 0005, Review-Bericht (M3 behoben, Restrisiko aus „Was danach offen bleibt“), Produktionscheckliste, Skill `sec-agent`. Ergebnisse unten im Plan notieren. Spec-Abdeckungstest grün. **Commit** `docs: record stage 8 results`

---

## Ergebnisse (2026-11-26)

**Stand:** 361 .NET-Tests (dreimal in Folge grün vor dem ersten Commit, einmal mit der Oberfläche) und 136 Angular-Tests grün; Angular-Build mit der schon vorher bestehenden Budget-Warnung (ca. 715 kB, Budget 500 kB).

**Gegenproben:**
- Ohne Stamp-Erneuerung bei der Vergabe: „Beförderung beendet Sitzungen“ rot.
- Ohne Faktorprüfung beim ersten Administrator: `InitialAdministrator_NeedsASecondFactor` rot.
- Ohne Kontosperre beim Entfernen der Faktoren: Specs 3 von 3 Läufen rot (3, 2 und 4 von 5 Administratoren verloren beide Faktoren); Application-Test 5 von 5 rot, mit Sperre 5 von 5 grün.

**Angriffsprobe** gegen `aspire start` mit Wegwerf-Volume (`Persistence__UseVolume=false`; `app-postgres-data` nicht eingebunden), Konfiguration nur als Environment Variables, Prüfintervall 2 s, Rate Limit erhöht: 14 von 14 Prüfungen bestanden.
- Erster Administrator: bestätigt ohne Faktor, auch nach Neustart, sowie mit 2FA vor dem Neustart ohne Rolle; nach dem Neustart Rolle, alte Sitzung 401.
- Konto ohne Faktor: Beförderung 409 `admin.no_strong_factor`.
- Vorher angelegter Passkey: Nachricht nennt Anzahl und Datum, alte Sitzung 401.
- Restrisiko bestätigt: neue Anmeldung mit diesem Passkey 204.
- API-Log (1670 Zeilen): kein Passwort, kein `credentialJson`, Token oder 2FA-Schlüssel; keine Einträge `fail`/`crit`.

**Abweichungen und Funde:**
- Die Nebenläufigkeitstests erkannten die fehlende Sperre zunächst nicht. Beide sind jetzt deterministisch (gesperrte Kontozeile bzw. Barriere im Fake).
- Die Vergabe beim Start verschickt keine Nachricht. Die Spec verlangt sie nur für Beförderungen in der Benutzerverwaltung.
- Vorbestehend seit Stufe 5, nicht geändert: Fällt die Security-Stamp-Prüfung eines widerrufenen Sitzungscookies in eine laufende Passkey-Anmeldung, geht deren Zustand verloren (erster Versuch 401, zweiter 204). Eine Änderung beträfe das Abmeldeverhalten und braucht eine eigene Entscheidung. Die Tests verwerfen die alte Sitzung vorher.
