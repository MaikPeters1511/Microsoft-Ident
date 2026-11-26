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
    And die Rückmeldung ist dieselbe wie bei falschen Zugangsdaten

  Scenario: Registrieren und Anmelden verrät nichts über vorhandene Konten
    Given eine freie und eine bereits registrierte Adresse
    When jemand beide mit einem selbst gewählten Passwort registriert und sich damit anmeldet
    Then sind alle Rückmeldungen für beide Adressen gleich

  Scenario: Sperre nach Fehlversuchen
    Given 5 Fehlversuche in Folge für ein Konto
    When innerhalb von 15 Minuten das richtige Passwort eingegeben wird
    Then beginnt keine Sitzung
    And der Inhaber wird per Nachricht über die Sperre informiert

  Scenario: Gleichzeitige Fehlversuche
    Given ein bestätigtes Konto
    When 18 falsche Passwörter gleichzeitig für dieses Konto eingehen
    Then werden höchstens 5 davon geprüft
    And der Inhaber wird genau einmal über die Sperre informiert
