Feature: Lokale Orchestrierung

  Rule: Lokale Orchestrierung

    Scenario: Anwendung lokal starten
      Given .NET 11 SDK, Node.js und laufendes Docker
      When der AppHost gestartet wird
      Then sind folgende Dienste betriebsbereit
        | dienst   |
        | postgres |
        | mailpit  |
        | api      |
        | web      |
