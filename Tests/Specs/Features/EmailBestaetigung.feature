Feature: E-Mail-Bestätigung

  Scenario: Konto bestätigen
    Given ein unbestätigtes Konto mit gültigem Bestätigungslink
    When der Inhaber den Link öffnet und sein Passwort eingibt
    Then ist das Konto bestätigt

  Scenario: Link ohne richtiges Passwort
    Given ein Konto, das eine fremde Person mit eigenem Passwort angelegt hat
    When der Inhaber der Adresse den Link mit einem anderen Passwort verwendet
    Then bleibt das Konto unbestätigt
    And die fremde Person kann sich nicht anmelden

  Scenario: Bestätigungslink ist abgelaufen oder verändert
    Given ein ungültiger Bestätigungslink
    When der Link geöffnet wird
    Then bleibt das Konto unbestätigt

  Scenario: Bestätigungsnachricht erneut anfordern
    When jemand für eine unbekannte Adresse eine neue Bestätigungsnachricht anfordert
    Then lautet die Rückmeldung wie bei einem unbestätigten Konto
    And an die unbekannte Adresse geht keine Nachricht
