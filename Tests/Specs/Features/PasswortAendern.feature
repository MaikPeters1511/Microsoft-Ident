Feature: Passwort ändern

  Scenario: Passwort ändern
    Given ein angemeldeter Inhaber ohne 2FA
    And er ist auf einem zweiten Gerät angemeldet
    When er mit richtigem aktuellem ein gültiges neues Passwort setzt
    Then gilt für ihn nur noch das neue Passwort
    And die andere Sitzung endet, die aktuelle bleibt
    And er wird über "Dein Passwort wurde geändert" benachrichtigt

  Scenario: Aktuelles Passwort falsch
    Given ein angemeldeter Inhaber ohne 2FA
    When er mit falschem aktuellem Passwort ein neues setzen will
    Then bleibt sein altes Passwort gültig

  # Die ändernde Anfrage prüft hier selbst den Security Stamp.
  Scenario: Eigene Sitzung bleibt, wenn die Änderung mit einer Sicherheitsprüfung zusammenfällt
    Given ein angemeldeter Inhaber ohne 2FA
    And die Sicherheitsprüfung wird erst in der ändernden Anfrage fällig
    When er mit richtigem aktuellem ein gültiges neues Passwort setzt
    Then bleibt die aktuelle Sitzung auch nach der nächsten Prüfung
