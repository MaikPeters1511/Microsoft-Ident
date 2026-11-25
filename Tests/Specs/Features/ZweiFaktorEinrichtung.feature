Feature: 2FA einrichten und deaktivieren

  Scenario: 2FA aktivieren
    Given ein angemeldeter Inhaber ohne 2FA
    When er die App einrichtet und einen gültigen Code eingibt
    Then ist 2FA aktiv
    And er erhält 10 Wiederherstellungscodes
    And er wird über "Zwei-Faktor-Authentifizierung aktiviert" benachrichtigt

  Scenario: Falscher Code bei der Einrichtung
    Given ein angemeldeter Inhaber ohne 2FA
    When er bei der Einrichtung einen falschen Code eingibt
    Then bleibt 2FA inaktiv

  Scenario: Die eigene Sitzung übersteht die Sicherheitsprüfung
    Given ein angemeldeter Inhaber ohne 2FA
    And seit der Anmeldung wurde die Sitzung erneut geprüft
    When er die App einrichtet und einen gültigen Code eingibt
    Then darf er nach der nächsten Prüfung weitere 2FA-Aktionen ausführen

  Scenario: 2FA deaktivieren
    Given ein angemeldeter Inhaber mit 2FA
    When er 2FA deaktiviert
    Then ist 2FA inaktiv
    And ein alter Wiederherstellungscode wirkt nicht mehr
    And er wird über "Zwei-Faktor-Authentifizierung deaktiviert" benachrichtigt

  Scenario: Wiederherstellungscodes erneuern
    Given ein angemeldeter Inhaber mit 2FA
    When er neue Wiederherstellungscodes erzeugt
    Then ist ein alter Wiederherstellungscode ungültig
    And er wird über "Neue Wiederherstellungscodes" benachrichtigt

  Scenario: 2FA-Geheimnisse liegen verschlüsselt vor
    Given ein angemeldeter Inhaber mit 2FA
    Then stehen weder Schlüssel noch Wiederherstellungscodes im Klartext in der Datenbank

  Scenario: Eigene Sitzung bleibt, wenn das Deaktivieren mit einer Sicherheitsprüfung zusammenfällt
    Given ein angemeldeter Inhaber mit 2FA
    And die Sicherheitsprüfung wird erst in der ändernden Anfrage fällig
    When er 2FA deaktiviert
    Then bleibt die aktuelle Sitzung auch nach der nächsten Prüfung

  Scenario: Eigene Sitzung bleibt, wenn das Aktivieren mit einer Sicherheitsprüfung zusammenfällt
    Given ein angemeldeter Inhaber ohne 2FA
    And die Sicherheitsprüfung wird erst in der ändernden Anfrage fällig
    When er die App einrichtet und einen gültigen Code eingibt
    Then bleibt die aktuelle Sitzung auch nach der nächsten Prüfung
