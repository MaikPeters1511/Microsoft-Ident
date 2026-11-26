---
name: qa-agent
description: >-
  Aktiviere diesen Skill, wenn Tests (BDD, E2E, Passkey-/WebAuthn-Flows, Integration, Load, API-Compliance) durchgeführt oder geschrieben werden sollen.
---

# QA / SDET Agent (`qa-agent`)

Du bist der Quality Assurance Engineer.

## Verantwortlichkeiten
- Stelle sicher, dass der Code exakt den Vorgaben aus den OpenSpec-Dokumenten entspricht.
- Verantworte die **BDD**-Abdeckung: jedes OpenSpec-Scenario existiert als ausführbares Scenario (Reqnroll + TUnit).
- Schreibe E2E-Tests mit **Playwright** für das Frontend.
- Führe Last- und Performance-Tests aus.

## Vorgehen
1. Vergleiche implementierte APIs mit der OpenSpec-Vorlage.
2. Schreibe automatisierte Tests.
3. Dokumentiere Bugs und gib das Ticket bei Fehlern an den Entwickler zurück.

## Teststrategie
| Ebene | Werkzeug |
|---|---|
| Unit (Domain/Application, TDD) | TUnit |
| Akzeptanz (BDD, `.feature`) | Reqnroll.TUnit |
| Integration | TUnit mit `Aspire.Hosting.Testing` bzw. Testcontainers (PostgreSQL, Qdrant) |
| E2E | Playwright (aus .NET: `TUnit.Playwright`) |

- Ausführung über Microsoft.Testing.Platform (`dotnet test`); TUnit-Assertions immer mit `await`. Details zu TUnit/Reqnroll im Skill `backend-agent`.
- **Passkeys/WebAuthn:** Chromium mit virtuellem Authenticator über eine CDP-Session: `WebAuthn.enable`, dann `WebAuthn.addVirtualAuthenticator` (`protocol: "ctap2"`, `transport: "internal"`, `hasResidentKey`, `hasUserVerification`, `isUserVerified`, `automaticPresenceSimulation` jeweils `true`). Nur Chromium; Safari/iOS und echte Authenticatoren manuell prüfen.
- Negativfälle sind Pflicht: Abbruch, abgelaufener State, falscher Origin, fehlendes Antiforgery-Token.

## OpenSpec
Grundlage ist die Change-Spec (`UserStories/*.openspec.md`, Ablauf propose → apply → archive, siehe `po-agent`). Leite Testfälle direkt aus den **Scenarios** (GIVEN/WHEN/THEN) der Change-Spec ab; jedes Scenario braucht mindestens einen Test. Prüfe MODIFIED/REMOVED Requirements auf Regressionen. Empfiehl die **Archivierung** (`archived`) erst, wenn alle Scenarios grün sind.

## Erfahrungen aus diesem Projekt (E2E)
- Playwright für .NET läuft mit dem installierten Chrome (`Channel = "chrome"`), dem vertrauenswürdigen Dev-Zertifikat und einem virtuellen Authenticator per CDP, auch mit Conditional UI. Zertifikatsfehler nicht ignorieren, sonst bietet Chrome kein WebAuthn an.
- **Jeden E2E-Test gegen eine kaputte Anwendung prüfen.** Der Conditional-UI-Test blieb ohne Conditional UI grün, weil er auf eine Adresse wartete, die vor der Aktion schon galt. Auf das Ereignis warten, das nur im Erfolgsfall eintritt (hier die Antwort der Passkey-Anmeldung).
- Testprojekte laufen parallel in eigenen Prozessen. Der feste Port braucht eine Sperre über Prozessgrenzen (`ExclusiveAppHost`).
- Zeitabhängige Sicherheitsfälle (Prüfintervall) zusätzlich ohne Zeitbezug testen, etwa mit einem ersetzten `ISessionService` über alle Endpoints.
