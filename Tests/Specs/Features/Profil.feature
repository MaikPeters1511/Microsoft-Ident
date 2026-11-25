Feature: Profilseite und Kontoeinstellungen

  Scenario: Profil ansehen
    Given ein angemeldeter Inhaber ohne 2FA
    When er sein Profil abruft
    Then sieht er seine E-Mail-Adresse und Einstellungen

  Scenario: Anzeigenamen ändern
    Given ein angemeldeter Inhaber ohne 2FA
    When er den Anzeigenamen "Maria" speichert
    Then lautet sein Anzeigename "Maria"

  Scenario: Anzeigename zu lang
    Given ein angemeldeter Inhaber ohne 2FA
    And sein Anzeigename ist "Maria"
    When er mehr als 50 Zeichen speichern will
    Then wird die Änderung abgelehnt
    And lautet sein Anzeigename "Maria"

  Scenario: Sprache folgt dem Konto
    Given ein angemeldeter Inhaber ohne 2FA
    And im Konto ist Sprache "en" und Theme "system" gespeichert
    When er sich auf einem anderen Gerät anmeldet
    Then liefert das Konto Sprache "en" und Theme "system"
    And eine danach ausgelöste Nachricht heißt "Reset your password"

  Scenario: Theme folgt dem Konto
    Given ein angemeldeter Inhaber ohne 2FA
    And im Konto ist Sprache "de" und Theme "dark" gespeichert
    When er sich auf einem anderen Gerät anmeldet
    Then liefert das Konto Sprache "de" und Theme "dark"
