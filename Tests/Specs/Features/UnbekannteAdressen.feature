Feature: Anmeldeversuche für unbekannte Adressen

  Scenario: Wiederholte Versuche für eine unbekannte Adresse
    Given eine Adresse ohne Konto
    When 15 falsche Passwörter gleichzeitig für diese Adresse eingehen
    Then wird jede dieser Anmeldungen abgelehnt
    And für die Adresse gilt wie bei einem Konto die Sperre
    And die Adresse steht nirgends im Klartext

  Scenario: Die Schreibweise der Adresse ändert den Zählstand nicht
    Given eine Adresse ohne Konto
    When je ein falsches Passwort in kleiner und in großer Schreibweise eingeht
    Then zählt für die Adresse ein gemeinsamer Stand von 2 Fehlversuchen

  Scenario: Alte Zählstände werden entfernt
    Given ein Zählstand von vor 25 Stunden und einer von vor 23 Stunden
    When abgelaufene Zählstände entfernt werden
    Then bleibt nur der jüngere erhalten
