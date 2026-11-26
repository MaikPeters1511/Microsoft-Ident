# Zeitunterschied bei der Registrierung beseitigen (Review L6) – Implementierungsplan (Stufe 11)

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** An der Dauer einer Registrierung lässt sich nicht mehr erkennen, ob die Adresse schon vergeben ist.

**Architecture:** Die Anfrage prüft nur die Eingaben und stellt die eigentliche Registrierung als Nachricht in die Wolverine-Warteschlange. Nachschlagen, Konto anlegen, Token und Nachricht folgen nach der Antwort. Damit hängt die Antwortzeit nicht mehr vom Kontobestand ab; es muss nichts nachgeahmt werden.

**Tech Stack:** unverändert; **keine neuen Pakete, keine Downloads, keine Migration.**

**Spec:** `UserStories/account-authentication.openspec.md`, Requirement „Registrierung“. Befund: `docs/security/review-2026-11.md`, L6.

## Global Constraints
- Branch `feature/account-authentication`; nicht pushen, nicht mergen. Conventional Commits mit `Co-Authored-By: Claude Sonnet 5.5 <noreply@anthropic.com>`. Commit nur nach grünem Lauf (`&&`).
- Test vor Implementierung, jeden neuen Test zuerst rot sehen. Alle Tests in `Tests/`.
- Jede Wolverine-Nachricht überschreibt `ToString()`; `CompleteRegistration` enthält ein Passwort.
- Statuscodes und Antworten bleiben: 202 bei gültiger Eingabe, 400 mit `email.invalid`, `password.tooShort`, `password.invalid`.
- Vor Testläufen `aspire stop --non-interactive`. Proben nur mit `Persistence__UseVolume=false`.

## Entwurfsentscheidung
| Weg | Bewertung |
|---|---|
| **Arbeit hinter die Antwort legen (gewählt)** | Unabhängig von Datenbank und Last, nichts einzustellen. |
| Feste Mindestdauer | Versagt, sobald die Arbeit unter Last länger dauert als die Mindestdauer. |
| Datenbankschritte nachahmen | Bei L2 blieb trotz Nachahmung ein Rest. |

**Preis der gewählten Lösung (mit der Freigabe zu bestätigen):**
- Scheitert die Verarbeitung (etwa Datenbank gerade nicht erreichbar), hat die Person trotzdem „angenommen“ gesehen. Heute bekommt sie einen Fehler. Der Fehler steht dann nur im Log; sie muss sich erneut registrieren.
- Die Warteschlange liegt im Arbeitsspeicher. Bei einem Neustart gehen noch nicht verarbeitete Registrierungen verloren. Das Passwort wird dadurch nirgends gespeichert.
- Unmittelbar nach der Antwort kann das Konto noch fehlen. Die Oberfläche verweist ohnehin auf das Postfach.

## Erfolgskriterium (vorab festgelegt)
`POST /api/auth/register`, einzelne Anfragen, vergebene und freie Adresse abwechselnd, Reihenfolge je Runde getauscht, 250 ms Pause vor jeder Messung; je **40 Runden, zwei Läufe**, in zwei Zuständen:
- **unter der Mailgrenze:** jede Runde trifft ein anderes vorhandenes Konto;
- **Mailgrenze ausgeschöpft:** immer dasselbe Konto.

Ein Lauf ist **nicht unterscheidbar**, wenn das Verhältnis der Mediane zwischen 0,90 und 1,10 liegt **und** die vergebene Adresse in 13 bis 27 von 40 Runden langsamer ist. **Knapp** heißt: Verhältnis erfüllt und Rundenzahl höchstens 2 außerhalb. Nur dann einmal alle vier Läufe wiederholen. Alle gemessenen Werte werden genannt.

**Folgeanfrage:** Direkt nach der Antwort (ohne Pause) wird `forgot-password` für eine unbeteiligte unbekannte Adresse gemessen, getrennt danach, ob die vorige Registrierung eine vergebene oder freie Adresse traf. Dasselbe Kriterium. So fällt auf, falls die Arbeit im Hintergrund die nächste Anfrage verrät.

**Entscheidung:**
- Alle vier Läufe der Antwortzeit **und** der Folgeanfrage erfüllt → L6 behoben.
- Antwortzeit erfüllt, Folgeanfrage nicht → L6 **teilweise** behoben, Werte nennen.
- Antwortzeit nicht erfüllt → **anhalten**, nicht committen, berichten.

---

### Task 1: Ausgangsmessung

**Files:** nur Wegwerfprogramm im Scratchpad (`timing3/`, auf Basis von `timing2/`)

- [ ] **Step 1:** App mit `Persistence__UseVolume=false RateLimit__PermitLimit=1000000 aspire start --non-interactive`. Vorhandene Konten vorab registrieren und 5 Sekunden warten (nach Task 2 entstehen sie erst nach der Antwort).
- [ ] **Step 2:** Antwortzeit und Folgeanfrage wie oben messen, alle Antworten 202. Ausgabe je Lauf: beide Mediane, Verhältnis, „vergebene langsamer in n von 40“, Bewertung.

### Task 2: Registrierung nach der Antwort verarbeiten

**Files:** Create: `src/Application/Abstractions/IRegistrationQueue.cs`, `src/Application/Features/Registration/CompleteRegistration.cs`, `src/Api/WolverineRegistrationQueue.cs`, `Tests/Specs/Steps/DeferredRegistrationSteps.cs`; Modify: Spec, `RegisterAccount.cs`, `src/Api/Program.cs`, `src/Api/Endpoints/RegistrationEndpoints.cs` (nur Kommentar), `Tests/Application.Tests/{RegistrationTests,Fakes}.cs`, `Tests/Specs/Features/Registrierung.feature`

**Interfaces – Produces:**
```csharp
public interface IRegistrationQueue { Task QueueAsync(CompleteRegistration registration); }

public record CompleteRegistration(EmailAddress Email, string Password, Language Language, Theme Theme)
{
    public override string ToString() => nameof(CompleteRegistration); // keine Inhalte in Logs
}

RegisterAccountHandler.Handle(RegisterAccount, IAccountDirectory, IRegistrationQueue) -> Task<RegisterAccountResult>
CompleteRegistrationHandler.Handle(CompleteRegistration, IAccountDirectory, IMailOutbox, PublicUrl, MailQuota) -> Task
```

- [ ] **Step 1: Spec.** Requirement „Registrierung“ ergänzen: „Eine gültige Registrierung MUST beantwortet werden, ohne auf die Prüfung, ob die Adresse vergeben ist, oder auf die Kontoanlage zu warten.“
```markdown
##### Scenario: Die Antwort wartet nicht auf die Kontoanlage
- **GIVEN** Konten können gerade nicht gespeichert werden
- **WHEN** ein Besucher sich mit gültiger Adresse und gültigem Passwort registriert
- **THEN** wird die Registrierung sofort angenommen
- **AND** die Bestätigungsnachricht kommt an, sobald wieder gespeichert werden kann
```
- [ ] **Step 2: Rote Specs.** Eine eigene Verbindung hält `LOCK TABLE "AspNetUsers" IN EXCLUSIVE MODE` (Lesen bleibt möglich, Schreiben wartet). Registrieren; die Antwort muss innerhalb von 5 Sekunden 202 sein, während die Sperre noch gehalten wird, und es darf noch keine Nachricht geben. Danach `ROLLBACK` und auf „Bitte bestätige dein Konto“ warten. Ohne die Änderung läuft die Anfrage in die 5 Sekunden. Die Sperre im `finally` lösen, damit ein roter Test keine anderen blockiert.
- [ ] **Step 3: Rote Application-Tests.** `FakeAccounts` zählt `Lookups` (Aufrufe von `FindByEmailAsync` und `TryCreateAsync`). Neu:
  1. Für eine freie **und** eine vergebene Adresse: `RegisterAccount` liefert `RegistrationAccepted`, `Lookups == 0`, genau eine `CompleteRegistration` in der Warteschlange, keine Nachricht.
  2. Ungültige Eingaben: nichts in der Warteschlange, kein Nachschlagen (bestehender Test wird erweitert).
  3. Die eingereihte Nachricht trägt normalisierte Adresse, Sprache und ein gültiges Theme (ungültiger Wert → `System`).
  Die bestehenden Tests führen beide Handler nacheinander aus (Hilfsmethode `Register`), ihre Aussagen bleiben unverändert.
- [ ] **Step 4: Implementierung.**
```csharp
public static class RegisterAccountHandler
{
    /// <summary>
    /// Prüft nur die Eingaben. Ob die Adresse vergeben ist, wird erst nach der Antwort geklärt, damit deren
    /// Dauer nichts darüber verrät.
    /// </summary>
    public static async Task<RegisterAccountResult> Handle(
        RegisterAccount command, IAccountDirectory accounts, IRegistrationQueue queue)
    {
        var errors = new List<string>();
        if (!EmailAddress.TryCreate(command.Email, out var email)) errors.Add("email.invalid");
        var password = command.Password ?? "";
        errors.AddRange(await accounts.ValidatePasswordAsync(password));
        if (errors.Count > 0) return new RegistrationRejected(errors);

        var theme = Enum.TryParse<Theme>(command.Theme, ignoreCase: true, out var t) && Enum.IsDefined(t) ? t : Theme.System;
        await queue.QueueAsync(new(email, password, Language.From(command.Language), theme));
        return new RegistrationAccepted();
    }
}

public static class CompleteRegistrationHandler
{
    public static async Task Handle(CompleteRegistration registration, IAccountDirectory accounts,
        IMailOutbox outbox, PublicUrl url, MailQuota quota)
    {
        var existing = await accounts.FindByEmailAsync(registration.Email);
        if (existing is null)
        {
            var created = await accounts.TryCreateAsync(new(
                registration.Email, registration.Password, registration.Language, registration.Theme));
            if (created is not null)
            {
                if (quota.TryTake(AccountMailKind.Confirmation, created.Email))
                    await ConfirmationMail.QueueAsync(created, accounts, outbox, url);
                return;
            }
            existing = await accounts.FindByEmailAsync(registration.Email); // paralleles Anlegen
        }
        // Bleibt: Die Arbeit im Hintergrund soll für beide Fälle ähnlich schwer sein.
        else accounts.SpendPasswordHashTime(registration.Password);

        if (existing is not null && quota.TryTake(AccountMailKind.AlreadyRegistered, existing.Email))
            await outbox.QueueAsync(new(AccountMailKind.AlreadyRegistered, existing.Email, existing.Language.Code, null));
    }
}
```
`WolverineRegistrationQueue(IMessageBus bus)` ruft `bus.PublishAsync(registration)`; Registrierung wie `WolverineMailOutbox`. `EmailAddress` und `Language` sind Value Objects; die Warteschlange ist lokal im Speicher, es wird nichts serialisiert. Verlangt Wolverine doch eine Serialisierung → **anhalten** und prüfen.
- [ ] **Step 5:** `dotnet test --solution App.slnx` → grün. Tests, die direkt nach der Registrierung ein Konto voraussetzen, fallen hier auf; sie warten auf die Nachricht, statt Pausen einzubauen. `MessageLoggingTests` muss `CompleteRegistration` erfassen (Gegenprobe: `ToString` entfernen → rot).
- [ ] **Step 6: Fehlerprobe** an der laufenden App: Datenbank anhalten, registrieren → 202 oder Fehler notieren; im API-Log stehen danach weder Passwort noch Adresse. Datenbank wieder starten. **Commit** `fix(auth): answer registration before looking up the address`

### Task 3: Messung und Doku

**Files:** Modify: `docs/security/{review-2026-11.md,production-checklist.md}`, neu `docs/adr/0007-registrierung-nach-der-antwort.md`, `.claude/skills/sec-agent/SKILL.md`, dieser Plan

- [ ] **Step 1:** Messung aus Task 1 wiederholen, Kriterium und Entscheidung anwenden.
- [ ] **Step 2:** Prüfen, dass der Befund M1 weiter behoben ist: Scenario „Registrieren und Anmelden verrät nichts über vorhandene Konten“ grün; zusätzlich von Hand ohne Pause zwischen Registrierung und Anmeldung, freie und vergebene Adresse → gleiche Antwort.
- [ ] **Step 3:** ADR 0007 (Entscheidung und Preis), Review-Bericht, Checkliste („gescheiterte Registrierungen im Log alarmieren“), Skill, Ergebnisse unten in diesem Plan. `dotnet test --solution App.slnx` dreimal grün. **Commit** `docs: record stage 11 results`

## Was danach offen bleibt
- Wer eine **freie** Adresse registriert, legt weiterhin ein unbestätigtes Konto an und löst eine Nachricht aus; wer das Postfach liest, erfährt, ob die Adresse frei war. Das ist so gewollt.
- Die Messungen gelten lokal.
- Gescheiterte oder bei einem Neustart verlorene Registrierungen werden nicht nachgeholt.
- L2 behält seinen Rest bei gleichzeitigen Anmeldeversuchen.

---

## Ergebnisse (2026-11-26)

**L6 ist behoben:** Alle vier Läufe der Antwortzeit und alle vier der Folgeanfrage erfüllen das Kriterium im ersten Anlauf. Werte im Review-Bericht. 431 .NET-Tests grün; keine Migration.

**Prüfungen:**
- Neues Scenario vor der Änderung rot (keine Antwort, solange das Speichern blockiert war), die neuen Application-Tests ebenfalls.
- `CompleteRegistration` ohne `ToString` → `MessageLoggingTests` rot.
- Datenbank angehalten: Registrierung 202, Verarbeitung in der Fehlerqueue, im API-Log (520 Zeilen) weder Adresse noch Passwort.
- M1 von Hand ohne Pause: freie und vergebene Adresse gleich.
- Alle Proben mit Wegwerf-Volume.

**Abweichungen:** keine. Kein vorhandener Test setzte voraus, dass das Konto schon vor der Antwort existiert.
