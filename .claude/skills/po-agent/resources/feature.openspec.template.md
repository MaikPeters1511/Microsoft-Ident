# Change: [Feature Name]

> **Status:** proposed | in-progress | archived
> Ablage: `UserStories/<feature-name>.openspec.md` (nach Abschluss: `UserStories/archive/YYYY-MM-DD-<feature-name>.openspec.md`)

## 1. Proposal (Why & What)
- **Why:** [Geschäftlicher Nutzen / Problem]
- **What Changes:** [Kurze Liste der Änderungen; Breaking Changes mit **BREAKING** markieren]
- **Impact:** [Betroffene Capabilities, Bounded Contexts, Layer]

## 2. User Stories
- Als [Rolle] möchte ich [Aktion], damit [Nutzen].

## 3. Requirements (Delta)

Formulierung mit **SHALL/MUST**. Jede Requirement hat mindestens ein Scenario (WHEN/THEN) und relevante Fehlerfälle. Jedes Scenario ist fachlich formuliert (BDD, Ubiquitous Language) und wird ein ausführbares Reqnroll-Scenario (Runner: TUnit).

### ADDED Requirements

#### Requirement: [Titel]
Das System SHALL [Fähigkeit].

##### Scenario: [Nutzeraktion / Fall]
- **GIVEN** [Ausgangslage, optional]
- **WHEN** [Auslöser]
- **THEN** [erwartetes Ergebnis]

### MODIFIED Requirements
<!-- Vollständigen neuen Requirement-Text angeben, nicht nur den Diff. Entfällt, wenn nicht relevant. -->

### REMOVED Requirements
<!-- Requirement + Begründung/Migration. Entfällt, wenn nicht relevant. -->

## 4. UI/UX Requirements
- **Komponenten**: [Liste der Bootstrap-6-/Angular-Standalone-Components]
- **State**: [Welcher State muss im Frontend verwaltet werden?]
- **i18n / a11y**: [DE/EN-Keys, ARIA/Keyboard-Anforderungen]

## 5. API & Backend Requirements
- **Authentifizierung/Autorisierung**: [Benötigte Rollen/Claims via Microsoft Identity]
- **Passkeys/WebAuthn** (falls betroffen): [Registrierung, Anmeldung, Verwaltung, Fallback, Account-Recovery]
- **Domain (DDD)**: [Bounded Context, Aggregate Roots, Value Objects, Domain Events]
- **Endpoints**:
  - `GET /api/[resource]`: [Beschreibung]
  - `POST /api/[resource]`: [Beschreibung]
- **Modelle/Entitäten (PostgreSQL)**:
  - `[EntityName]`: [Felder, z.B. Id (Guid), Name (string)]

## 6. KI/AI Requirements (Optional)
- **Vektorsuche (Qdrant)**: [Ja/Nein]
- **Prompt/System Message**: [Falls relevant]

## 7. Design (Technischer Ansatz)
[Architekturentscheidungen, Alternativen, Risiken; bei größeren Entscheidungen Verweis auf ADR in `docs/adr/`]

## 8. Tasks (Implementierungs-Checkliste)
- [ ] 1. Scenarios als `.feature` + Step Definitions schreiben (BDD, Red) – Ordner `Tests/`
- [ ] 2. Backend per TDD implementieren (Domain → Application → Infrastructure → Web)
- [ ] 3. Frontend implementieren (Angular 22, Bootstrap 6, i18n, ARIA)
- [ ] 4. E2E-/Compliance-Tests (QA) grün
- [ ] 5. Doku/OpenAPI aktualisiert

## 9. Acceptance Criteria (DoD)
- [ ] Jedes Scenario aus Abschnitt 3 ist durch einen automatisierten Test abgedeckt und grün.
- [ ] Backend API (.NET 11, C# 15) ist implementiert und getestet (TUnit, Reqnroll).
- [ ] Angular 22 Komponente ist implementiert und gestylt (Bootstrap 6).
- [ ] E2E Tests (QA Agent) sind grün.
- [ ] Swagger/OpenAPI Compliance ist gegeben.
- [ ] Spec ist archiviert (Status `archived`, Requirements ggf. in `UserStories/specs/<capability>.openspec.md` übernommen).
