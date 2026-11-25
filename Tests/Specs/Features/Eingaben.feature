Feature: Unzulässige Zeichen in Eingaben

  Scenario: Kontokennung mit Nullzeichen
    When Bestätigung und Zurücksetzen mit einer Kennung samt Nullzeichen aufgerufen werden
    Then gelten beide Links als ungültig
