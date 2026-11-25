Feature: Passkeys verwalten

  Scenario: Passkey umbenennen
    Given ein angemeldeter Passkey-Inhaber mit 1 Passkeys
    When er seinen Passkey in "Laptop" umbenennt
    Then zeigt seine Liste den Namen "Laptop"

  Scenario: Ungültiger Name
    Given ein angemeldeter Passkey-Inhaber mit 1 Passkeys
    When er einen leeren und einen zu langen Namen vergibt
    Then zeigt seine Liste den Namen "Passkey 1"

  Scenario: Passkey löschen
    Given ein angemeldeter Passkey-Inhaber mit 1 Passkeys
    When er seinen Passkey löscht
    Then wird kein Passkey gespeichert
    And die Anmeldung mit Passwort bleibt möglich
    And er erhält die Nachricht "Passkey entfernt"

  Scenario: Fremder Passkey
    Given ein angemeldeter Passkey-Inhaber mit 1 Passkeys
    When ein anderes Konto diesen Passkey umbenennen und löschen will
    Then wird beides wie ein unbekannter Passkey abgelehnt
    And zeigt seine Liste den Namen "Passkey 1"
