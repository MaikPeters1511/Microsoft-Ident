Feature: Passkey hinzufügen

  Scenario: Passkey hinzufügen
    Given ein angemeldeter Passkey-Inhaber
    When er einen Passkey anlegt
    Then erscheint der Passkey in seiner Liste
    And er erhält die Nachricht "Neuer Passkey"

  Scenario: Vorgang am Gerät abgebrochen
    Given ein angemeldeter Passkey-Inhaber
    When er den Vorgang beginnt und am Gerät abbricht
    Then wird kein Passkey gespeichert
    And ein neuer Versuch gelingt

  Scenario: Höchstzahl erreicht
    Given ein angemeldeter Passkey-Inhaber mit 10 Passkeys
    When er einen weiteren hinzufügen will
    Then wird dies mit der Begründung "passkey.limit" abgelehnt

  Scenario: Antwort gehört zu einem anderen Konto
    Given ein angemeldeter Passkey-Inhaber
    When eine für ein anderes Konto erzeugte Registrierung samt Zustand eingereicht wird
    Then wird sie abgelehnt und nichts gespeichert

  Scenario: Mitgeschnittene Registrierung wirkt kein zweites Mal
    Given ein angemeldeter Passkey-Inhaber
    When eine eingelöste Registrierung nach dem Löschen samt Cookie erneut eingereicht wird
    Then wird sie abgelehnt und nichts gespeichert
