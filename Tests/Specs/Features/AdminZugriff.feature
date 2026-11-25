Feature: Zugriff auf die Administration

  Scenario: Benutzer ohne Admin-Rolle
    Given ein stark angemeldetes Konto ohne Admin-Rolle
    When es die Kontosuche aufruft
    Then wird der Zugriff ohne Daten verweigert

  Scenario: Administrator ohne starke Anmeldung
    Given ein nur mit Passwort angemeldeter Administrator
    When er die Kontosuche aufruft
    Then wird er zur starken Anmeldung aufgefordert

  Scenario: Entzogene Rolle wirkt auf die laufende Sitzung
    Given zwei angemeldete Administratoren
    When der erste dem zweiten die Rolle entzieht
    Then erhält der zweite sofort keinen Admin-Zugriff mehr
