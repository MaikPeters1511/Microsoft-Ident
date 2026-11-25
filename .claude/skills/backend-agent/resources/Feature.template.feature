# Titel und Scenarios wörtlich aus UserStories/<feature>.openspec.md übernehmen.
Feature: [Capability]

  Rule: [Requirement-Titel]

    Scenario: [Erfolgsfall]
      Given [fachliche Ausgangslage]
      When [Aktion der Rolle]
      Then [beobachtbares Ergebnis]

    Scenario Outline: [Fehlerfall]
      Given [fachliche Ausgangslage]
      When [Aktion mit "<eingabe>"]
      Then [Ablehnung mit "<grund>"]

      Examples:
        | eingabe | grund   |
        | [Wert]  | [Grund] |
