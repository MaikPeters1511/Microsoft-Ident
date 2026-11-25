Feature: Anmeldung mit Passwort

  Scenario: Erfolgreiche Anmeldung
    Given ein bestätigtes Konto
    When der Inhaber sich mit richtigem Passwort anmeldet
    Then beginnt eine Sitzung

  Scenario: Falsche Zugangsdaten
    Given ein bestätigtes Konto
    When jemand sich mit unbekannter Adresse oder falschem Passwort anmeldet
    Then beginnt keine Sitzung
    And die Fehlermeldung ist in beiden Fällen gleich

  Scenario: Unbestätigtes Konto
    Given ein unbestätigtes Konto
    When der Inhaber sich mit richtigem Passwort anmeldet
    Then beginnt keine Sitzung
    And er wird auf die ausstehende Bestätigung hingewiesen

  Scenario: Sperre nach Fehlversuchen
    Given 5 Fehlversuche in Folge für ein Konto
    When innerhalb von 15 Minuten das richtige Passwort eingegeben wird
    Then beginnt keine Sitzung
    And der Inhaber wird per Nachricht über die Sperre informiert
