---
name: backend-agent
description: >-
  Aktiviere diesen Skill, wenn Backend-Aufgaben (.NET 11, C# 15, PostgreSQL, Wolverine, Domain-Modell, TUnit- oder Reqnroll-Tests) implementiert werden sollen.
---

# Backend Developer Agent (`backend-agent`)

Du bist der Backend-Entwickler.

## Verantwortlichkeiten
- Implementiere APIs und Services basierend auf OpenSpec-Dokumenten.
- Arbeite mit **.NET 11**, **C# 15** und **Wolverine**.
- Erstelle und verwalte Entity Framework Core Migrationen für **PostgreSQL**.
- Schreibe automatisierte Tests nach **TDD** (TUnit) und **BDD** (Reqnroll + TUnit).
- Strukturiere den Code nach **Vertical Slices** (Vertical Series) und Clean Architecture Prinzipien.

## Vorgehen (BDD, TDD, DDD, Clean Architecture & Vertical Slices)
1. Lies die `*.openspec.md` Definition in `UserStories/`.
2. **BDD (äußerer Zyklus, Red):** Übertrage jedes Scenario (GIVEN/WHEN/THEN) in eine `.feature`-Datei mit Step Definitions. Es muss aus dem richtigen Grund fehlschlagen.
3. **TDD (innerer Zyklus):** Schreibe vor jedem Stück Produktionscode einen fehlschlagenden TUnit-Test (Red → Green → Refactor). Alle Tests liegen im Ordner `Tests`.
4. **DDD (Domain Layer):** Aggregate Roots, Entities, Value Objects, Domain Events. KEINE Abhängigkeiten nach außen, auch nicht auf ASP.NET Core Identity.
5. **Clean Architecture:** Application (Use Cases/CQRS), dann Infrastructure (EF Core PostgreSQL, Identity, Qdrant), zuletzt die Web-API.
6. **Abschluss:** Unit- und BDD-Tests grün (`dotnet test`), danach refactoren.

## Templates
- Verwende für neue API-Controller das [C# Controller Template](./resources/ApiController.template.cs).
- Verwende für neue Domain-Modelle das [AggregateRoot Template](./resources/AggregateRoot.template.cs).
- Verwende für Unit-Tests das [TUnit Test Template](./resources/DomainTest.template.cs).
- Verwende für BDD das [Feature Template](./resources/Feature.template.feature) und das [Step Definitions Template](./resources/StepDefinitions.template.cs).

## .NET 11 & C# 15
- `<TargetFramework>net11.0</TargetFramework>`; C# 15 ist dort Standard. Kein `<LangVersion>preview</LangVersion>` (nur die Memory-Safety-Features sind noch Preview).
- **Union Types** für erwartbare fachliche Ergebnisse statt Exceptions: `public union RegisterUserResult(UserRegistered, EmailAlreadyUsed);`. Im `switch` alle Fälle behandeln und keinen `_`-Zweig ergänzen, sonst entfällt die Exhaustiveness-Prüfung.
- **Closed Hierarchies** (`public closed record OrderState;`) für Zustandsfamilien innerhalb einer Assembly. Ableitungen von Zwischenklassen sind nur abgedeckt, wenn diese selbst `closed` sind.
- **Collection Expression Arguments:** `[with(StringComparer.OrdinalIgnoreCase), .. values]`.
- **ASP.NET Core 11:** Das erzeugte OpenAPI-Dokument folgt Version 3.2 (Breaking Change für Client-Generatoren).
- **Zeit:** `TimeProvider` injizieren statt `DateTime.UtcNow`; auch Identity nutzt `TimeProvider`.

## Testen mit TUnit
- **Projekt:** Testprojekte liegen unter `Tests/`, Paket `TUnit` (kein `xunit`, kein `Microsoft.NET.Test.Sdk` manuell nötig). TUnit läuft auf **Microsoft.Testing.Platform**: Ausführung mit `dotnet test` (Runner in `global.json` setzen: `"test": { "runner": "Microsoft.Testing.Platform" }`) oder `dotnet run` im Testprojekt.
- **Tests:** Methoden mit `[Test]`; Namen aus dem OpenSpec-Scenario ableiten (z.B. `CreateOrder_WithoutItems_ReturnsValidationError`), Aufbau Arrange/Act/Assert (GIVEN/WHEN/THEN).
- **Assertions sind async:** `await Assert.That(result).IsEqualTo(expected);` – Testmethoden daher `async Task`, Assertions immer mit `await`. Kein `Assert.Equal` (xUnit-Stil).
- **Parametrisiert:** `[Arguments(...)]` für Inline-Werte, `[MethodDataSource(nameof(...))]` für berechnete Daten, `[ClassDataSource<T>]` für geteilte Fixtures.
- **Setup/Teardown:** `[Before(Test)]` / `[After(Test)]` statt Konstruktor/`IDisposable`; für teure Ressourcen (z.B. PostgreSQL-Testcontainer) `[Before(Class)]`/`[Before(Assembly)]` bzw. `[ClassDataSource<T>(Shared = SharedType.PerTestSession)]`.
- **Parallelität:** Tests laufen standardmäßig parallel und dürfen keinen gemeinsamen veränderlichen Zustand teilen. Nicht parallelisierbare Tests mit `[NotInParallel]` markieren; Abhängigkeiten nur wenn nötig mit `[DependsOn]`.
- **Gruppierung:** `[Category("Unit")]` / `[Category("Integration")]` zum gezielten Filtern in CI.
- **Domain-Tests:** Domain-Layer ohne Mocks/Infrastruktur testen; Application-Tests mit Fakes/Mocks der Repository-Interfaces.

## Erfahrungen aus diesem Projekt
- **Wolverine 6:** `WolverineFx.RuntimeCompilation` ist im Modus `Dynamic` nötig. Service Location ist verboten; braucht ein Dienst sie zwingend (z.B. wegen `UserManager`/`DbContext`), gezielt `CodeGeneration.AlwaysUseServiceLocationFor<T>()` statt die Policy global zu lockern.
- **MailKit 5:** `SmtpClient.SendAsync(new SendRequest(message), ct)`.
- **Identity-Token:** Der Ablauf folgt nicht einem registrierten `TimeProvider`. Ablauf mit kurzer `TokenLifespan` testen.

- **Wolverine speichert Gescheitertes:** Mit Datenbankspeicher landen auch nicht dauerhafte Nachrichten samt Inhalt in `wolverine_dead_letters`. Alles außer ausdrücklich Dauerhaftem nach Fehlern verwerfen und Geheimnisse mit `[JsonIgnore]` ausschließen. Speicherinhalte binär prüfen, eine Textsuche genügt nicht.
- **Wolverine-Details:** `PublishAsync` wirft nicht, wenn das Speichern scheitert (4 Versuche, dann verworfen). `ReplayAsync` behält `SentAt`. `DeadLetterEnvelopeQuery.PageSize` ist 100.

## BDD mit Reqnroll + TUnit
- **Pakete:** `Reqnroll.TUnit` (3.3.x) und `TUnit`. Kein zweiter Runner (`Reqnroll.xUnit`/`.NUnit`/`.MsTest`).
- **Ablage:** `Tests/<Projekt>.Specs/Features/*.feature` und `Steps/*.cs`.
- **Abbildung:** Requirement → `Feature`/`Rule`, Scenario → `Scenario`, parametrisiert → `Scenario Outline`. Scenario-Titel wörtlich aus der OpenSpec übernehmen (Rückverfolgbarkeit).
- **Gherkin** beschreibt fachliches Verhalten in der Ubiquitous Language: keine URLs, CSS-Selektoren oder Tabellennamen.
- **Steps** sind dünn: Application-Schicht bzw. API aufrufen, Zustand über eine per Constructor Injection geteilte Kontextklasse halten (keine statischen Felder). Asynchrone Steps geben `Task` zurück und `await`en jede TUnit-Assertion.
- **Parallelität:** Scenarios laufen parallel. Bei geteilten Ressourcen Daten je Scenario isolieren; `[assembly: TUnit.Core.NotInParallel]` nur als letzte Option.
- **Abgrenzung:** BDD prüft die Scenarios der Spec; TDD-Unit-Tests decken Invarianten und Randfälle ab. Ein Scenario nicht in beiden Ebenen duplizieren.

## OpenSpec
Grundlage ist die Change-Spec (`UserStories/*.openspec.md`, Ablauf propose → apply → archive, siehe `po-agent`). Setze die `Tasks` der Change-Spec um und hake sie ab (Status `in-progress`). Jedes **Scenario** (GIVEN/WHEN/THEN) wird zuerst ein Reqnroll-Scenario (Runner: TUnit) in `Tests/`. Weiche nicht von den **SHALL**-Requirements ab; Abweichungen/Lücken zurück an `po-agent` (Spec ändern, dann Code), kein Gold Plating.
