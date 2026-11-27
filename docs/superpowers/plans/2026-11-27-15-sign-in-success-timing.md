# Gleiche Mindestdauer auch für erfolgreiche Prüfungen (Befund M4) – Implementierungsplan (Stufe 15)

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Die Dauer einer abgelehnten Anmeldung verrät weder, ob das Passwort richtig war, noch über „Registrieren, dann anmelden“, ob eine Adresse vergeben ist.

**Architecture:** `CredentialGate` füllt das vorhandene Zeitfenster (`AttemptSlot`, 100 ms, unter der Kontosperre) nach **jeder** Prüfung, gelungen oder nicht, einschließlich Zählen bzw. Zurücksetzen. Das gilt damit für Anmeldung, zweiten Faktor, 2FA-Einrichtung, Passwortänderung und Bestätigung. Gesperrte Konten prüfen weiterhin nichts und warten nicht.

**Tech Stack:** unverändert; **keine neuen Pakete, keine Downloads, keine Migration.**

**Spec:** `UserStories/account-authentication.openspec.md` (Ergänzung in Task 1; mit der Freigabe dieses Plans zugestimmt).

## Befund M4 (gemessen 2026-11-27, je 20 Paare)
| Versuch | langsam | schnell | langsamer in |
|---|---|---|---|
| A: mit eigenem Passwort registrieren, dann anmelden | vergeben 158 ms (145–170) | frei 98 ms (91–107) | 20 von 20 |
| B: unbestätigtes Konto | falsches Passwort 148 ms (140–166) | richtiges Passwort 91 ms (78–109) | 20 von 20 |

Beide Antworten sind jeweils 401. **Ursache:** Seit Stufe 12 (`d2d3bf9`) wartet nur der Fehlversuch das Fenster ab. Plan und Test verlangten sogar, dass die erfolgreiche Prüfung kurz bleibt; die Abfolge aus M1 wurde nicht auf die Dauer gemessen.

## Entwurfsentscheidung
| Weg | Bewertung |
|---|---|
| **Fenster nach jeder Prüfung, unter der Sperre (gewählt)** | Kleine Änderung an der einzigen Prüfstelle; wirkt auch bei gleichzeitigen Anfragen gleich. Nach der Sperre bleiben kleine Unterschiede (Speichern beim Commit, ein Nachschlagen bei Erfolg), die die Messung bewerten muss. |
| Jede abgelehnte Antwort auf eine feste Gesamtdauer auffüllen | Deckt auch die Arbeit nach der Sperre ab, muss aber länger sein, verlängert alle Ablehnungen und lässt gleichzeitige Anfragen unverändert unterschiedlich. |
| Nur bei abgelehnter Anmeldung nachwarten | Der Handler weiß erst nach der Sperre, ob er ablehnt; zweite Stelle mit Zeitlogik, bei Gleichzeitigkeit unterscheidbar. |

**Preis:** Jede **erfolgreiche** Prüfung dauert mindestens 100 ms unter der Sperre (bisher gemessen etwa 57 ms einzeln). Gleichzeitige Anmeldungen **desselben** Kontos laufen in Schritten von mindestens 100 ms nacheinander und halten dabei je eine Datenbankverbindung. Verschiedene Konten sind nicht betroffen.

## Global Constraints
- Branch `feature/account-authentication`; nicht pushen, nicht mergen. Conventional Commits mit `Co-Authored-By: Claude Sonnet 5.5 <noreply@anthropic.com>`. Commit nur nach grünem Lauf (`&&`).
- Test vor Implementierung, jeden neuen Test zuerst rot sehen. Alle Tests in `Tests/`.
- Das Fenster bleibt 100 ms und **nicht konfigurierbar**.
- Das Volume `app-postgres-data` enthält ein echtes lokales Konto: **nicht löschen**; Messungen nur in der Testumgebung (`Persistence:UseVolume=false`). Vor Testläufen `aspire stop --non-interactive`. Wegwerfdateien heißen `Tmp*` und werden samt Resten unter `obj/` gelöscht.

## Erfolgskriterium (vorab festgelegt, wie Stufe 12)
Je Szenario **240 Paare** aus zwei getrennten Starts der App (je 120), Reihenfolge je Paar abwechselnd, davor zwei Paare zum Aufwärmen, je Paar neue Konten.

| Szenario | Vergleich |
|---|---|
| A | Registrieren mit eigenem Passwort, 700 ms warten, anmelden: Adresse vergeben gegen frei |
| B | unbestätigtes Konto: falsches gegen richtiges Passwort |
| C | administrativ gesperrtes Konto: falsches gegen richtiges Passwort |

**Nicht unterscheidbar:** Der erstgenannte Fall ist in **105 bis 135** von 240 Paaren langsamer **und** das Verhältnis der Mediane liegt zwischen 0,98 und 1,02. **Knapp** (höchstens 5 Paare außerhalb, Verhältnis erfüllt): das Szenario einmal wiederholen und beide Ergebnisse nennen.

**Entscheidung:**
- A, B und C erfüllt → M4 behoben.
- Nicht erfüllt, aber der Abstand der Mediane in jedem Szenario unter 10 ms → Änderung behalten, M4 „teilweise behoben“, Werte und nächste Wege vorlegen.
- In einem Szenario 10 ms Abstand oder mehr → **anhalten, nicht committen**, Werte vorlegen.

---

### Task 1: Spec, rote Tests, Zeitfenster

**Files:** Modify: `UserStories/account-authentication.openspec.md`, `Tests/Application.Tests/AttemptSlotTests.cs`, `Tests/spec-coverage.md`, `src/Application/Features/Session/{CredentialGate,AttemptSlot}.cs`

- [x] **Step 1: Spec.** An den Text von „Requirement: Anmeldung mit Passwort“ (vor `##### Scenario: Erfolgreiche Anmeldung`) anhängen:
> Auch die Dauer MUST NOT erkennen lassen, ob bei einer abgelehnten Anmeldung das Passwort richtig war. Jede Prüfung eines Passworts oder Codes MUST deshalb dieselbe Mindestdauer belegen, ob sie gelingt oder nicht.

Nach dem Scenario „Falsche Zugangsdaten“ einfügen:
```markdown
##### Scenario: Abgelehnte Anmeldung verrät das richtige Passwort nicht
- **GIVEN** ein unbestätigtes oder administrativ gesperrtes Konto
- **WHEN** jemand sich einmal mit falschem und einmal mit richtigem Passwort anmeldet
- **THEN** ist die Rückmeldung beide Male dieselbe
- **AND** beide Prüfungen belegen mindestens dieselbe Zeitspanne
```
Im Änderungsverlauf vor `## 4. UI/UX Requirements`:
```markdown
- **2026-11-27 (Security-Review M4, vom Product Owner freigegeben):** *MODIFIED* „Anmeldung mit Passwort“: Auch gelungene Prüfungen belegen die Mindestdauer. Sonst verriet die Dauer einer Ablehnung das richtige Passwort und über Registrieren und Anmelden, ob eine Adresse vergeben war.
```
In `Tests/spec-coverage.md` eine Zeile:
```markdown
| Abgelehnte Anmeldung verrät das richtige Passwort nicht | `Tests/Application.Tests/AttemptSlotTests.cs` | `DeniedSignIn_FillsTheSlot_WithRightAndWrongPassword` |
```
- [x] **Step 2: Rote Tests.** In `AttemptSlotTests.cs` den Test `SuccessfulSignIn_IsNotDelayed` (samt Kommentarfreiheit davor) **ersetzen** durch:
```csharp
    // Eine gelungene Prüfung muss gleich lang sein: Bei einem unbestätigten oder gesperrten Konto folgt trotzdem
    // eine Ablehnung, und eine kurze Dauer verriete dann das richtige Passwort.
    [Test]
    public async Task SuccessfulCheck_FillsTheSlotUnderTheLock()
    {
        await SignIn(Known, Right);

        await Assert.That(_accounts.TimeUnderLock).IsGreaterThanOrEqualTo(AtLeast);
    }

    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task DeniedSignIn_FillsTheSlot_WithRightAndWrongPassword(bool blocked)
    {
        const string other = "b@example.test";
        _accounts.Add(other, Right, confirmed: blocked);
        if (blocked) _accounts.SetBlocked(other);

        foreach (var password in new[] { Wrong, Right })
        {
            var denied = false;
            var duration = await DurationOf(async () => denied = await SignIn(other, password) is SignInDenied);

            await Assert.That(denied).IsTrue();
            await Assert.That(duration).IsGreaterThanOrEqualTo(AtLeast);
        }
    }

    [Test]
    public async Task CorrectSecondFactor_FillsTheSlotUnderTheLock()
    {
        _accounts.SetTwoFactor(Known, true);

        var signedIn = await SignInWithSecondFactorHandler.Handle(new(Known, "", FakeSecondFactor.Code, false),
            _accounts, _accounts, new FakeSecondFactor(_accounts), new RecordingOutbox(), _slot);

        await Assert.That(signedIn).IsTrue();
        await Assert.That(_accounts.TimeUnderLock).IsGreaterThanOrEqualTo(AtLeast);
    }
```
Im `FakeAccounts` ist die Konto-ID die E-Mail-Adresse und der Stamp leer.
- [x] **Step 3:** `dotnet test --project Tests/Application.Tests -- --treenode-filter "/*/*/AttemptSlotTests/*"` → genau die neuen Tests rot, jeweils wegen zu kurzer Dauer. `LockedAttempts_DoNotWait` bleibt grün.
- [x] **Step 4: Implementierung** in `CredentialGate.TryAsync`, der Block in `ExclusiveAsync` wird:
```csharp
        var (passed, wasLocked, justLocked) = await credentials.ExclusiveAsync(account, async () =>
        {
            if (await credentials.IsLockedAsync(account)) return (false, true, false);
            var started = slot.Start();
            var verified = await verify();
            var locksNow = false;
            if (!verified) locksNow = await credentials.RegisterFailureAsync(account);
            else if (resetFailuresOnSuccess) await credentials.ResetFailuresAsync(account);
            // Gelungen oder nicht: Beide Wege belegen dasselbe Fenster. Auch eine gelungene Prüfung kann
            // abgelehnt werden (unbestätigt, gesperrt), und dann darf die Dauer nichts verraten.
            await slot.FillAsync(started);
            return (verified, false, locksNow);
        });
```
Den Klassenkommentar von `AttemptSlot` ersetzen durch:
```csharp
/// <summary>
/// Mindestdauer jeder Prüfung eines Passworts oder Codes unter der Sperre, gelungen oder nicht. Gleichzeitige
/// Versuche laufen dort nacheinander; ohne feste Dauer verriete die Zeit, ob es ein Konto gibt oder ob das
/// Passwort richtig war. Wirkt nur, solange die Arbeit kürzer ist als das Fenster.
/// </summary>
```
- [x] **Step 5:** `dotnet test --solution App.slnx` grün, besonders „Gleichzeitige Fehlversuche“ und die Scenarios mit parallelen Anfragen. **Gegenprobe:** `FillAsync` wieder nur im Fehlerfall → die neuen Tests rot; danach wiederherstellen und mit `cmp` prüfen.

### Task 2: Messung an der Testumgebung

**Files:** nur Wegwerfdateien `Tests/Specs/Features/TmpTimingProbe.feature` und `Tests/Specs/Steps/TmpTimingProbeSteps.cs` (Vorlage aus der Messung vom Review, im Scratchpad unter `sec/`; falls nicht mehr vorhanden, neu schreiben)

- [x] **Step 1:** Das Wegwerfprogramm auf A, B und C erweitern. Anzahl der Paare, Wartezeit (700 ms) und Aufwärmpaare wie im Kriterium. Für C sperrt `AdminFixture.AsInitialAsync` das bestätigte Konto über `POST /api/admin/users/{id}/block` (ID über `AdminFixture.IdOfAsync`). Ausgegeben werden je Szenario Anzahl „langsamer“, beide Mediane, Verhältnis, Bereiche und alle Statuscodes (erwartet nur 401). Läuft eine Adresse A nicht durch (Registrierung nach 700 ms nicht verarbeitet), fällt das an den Zeiten auf: Vor jedem Paar für „frei“ prüfen, dass die Bestätigungsnachricht vorliegt, **nach** der Zeitmessung.
- [x] **Step 2: Gegenprobe des Messprogramms** vor der eigentlichen Messung: mit dem Stand **vor** Task 1 (`git stash push -- src/Application`) 20 Paare je Szenario → A, B und C unterscheidbar. Danach `git stash pop`, mit `git diff --stat` prüfen.
- [x] **Step 3:** Messung mit der Änderung, zwei Starts mit je 120 Paaren, im Hintergrund (länger als 10 Minuten). Kriterium und Entscheidung anwenden. Zusätzlich je 20 erfolgreiche Einzelanmeldungen messen (Median, für den Preis).
- [x] **Step 4:** Wegwerfdateien und Reste unter `Tests/Specs/obj` löschen, `find Tests -name 'Tmp*'` leer.

### Task 3: Doku und Abschluss

**Files:** Modify: `docs/security/{review-2026-11.md,production-checklist.md}`, `docs/adr/0006-anmeldeversuche-unbekannter-adressen.md`, `.claude/skills/sec-agent/SKILL.md`, `docs/superpowers/plans/2026-11-26-12-sign-in-slot.md` (Nachtrag), dieser Plan

- [x] **Step 1:** Review-Bericht: Befund M4 in die Tabelle (Ursache, Herkunft aus Stufe 12, Status nach Entscheidung), eigener Abschnitt mit Werten vorher und nachher, Preis, Grenzen. Den Satz zu Stufe 12, dass erfolgreiche Anmeldungen nicht verlängert werden, berichtigen. Checkliste: Das Zeitfenster deckt jetzt auch gelungene Prüfungen ab; auf der Zielumgebung unter Last neu messen.
- [x] **Step 2:** ADR 0006: Ergänzung mit Entscheidung und Preis. sec-agent-Skill, Abschnitt Erfahrungen:
  - „Eine Zeitangleichung muss **alle** Ausgänge mit gleicher Antwort erfassen, auch den gelungenen, der danach abgelehnt wird. Nach jeder Änderung am Zeitverhalten alle früheren Enumeration-Abfolgen (M1: registrieren, dann anmelden) erneut **messen**, nicht nur die Statuscodes prüfen.“
  - Plan Stufe 12: Nachtrag mit Verweis auf M4.
- [x] **Step 3:** `dotnet test --solution App.slnx` dreimal grün, `npm run test:web` grün. **Commits:** `fix(auth): give successful checks the same minimum duration` (Code, Tests, Spec) und `docs: record stage 15 results`.

## Was danach offen bleibt
- Dauert die Arbeit unter Last länger als 100 ms, ist der Unterschied wieder da.
- Der Rest von L2 (gleichzeitige Versuche, unbekannte gegen vorhandene Adresse) wird durch diese Änderung nicht angegangen und nicht neu gemessen.
- Gemessen werden einzelne Anfragen nacheinander; gleichzeitige Abfolgen für A bis C werden nicht gemessen.
- Die Messungen gelten lokal. Passkey-Anmeldung benutzt das Fenster nicht und wurde nicht auf Zeitunterschiede untersucht.

---

## Ergebnisse (2026-11-27)

**M4 ist nach dem vorab festgelegten Kriterium behoben.** A: 111 von 240, Verhältnis 0,997. B: 120 von 240, 1,002. C: 121 von 240, 0,999. Keine Wiederholung nötig; Werte vorher und nachher im Review-Bericht. Erfolgreiche Anmeldung im Median 152 statt 82 ms.

**Prüfungen:** Die vier neuen Testfälle vorher rot (gelungene Prüfung unter 1 ms). Gegenprobe mit Warten nur im Fehlerfall: dieselben vier rot, Datei danach bytegleich. Messprogramm am alten Stand: A, B und C je 20 von 20. Dreimal alle .NET-Tests und die Angular-Tests grün (siehe Commit). `dotnet build` ohne Warnungen.

**Abweichungen:** Keine inhaltlichen. Mit C wurde auch das gesperrte Konto gemessen, das im Review nur aus dem Code geschlossen war. Die Wartezeit nach der Registrierung betrug wie geplant 700 ms; für jede freie Adresse lag die Bestätigungsnachricht vor.

