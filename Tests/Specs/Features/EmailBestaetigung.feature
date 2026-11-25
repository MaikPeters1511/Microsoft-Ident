Feature: E-Mail-Bestätigung

  Scenario: Konto bestätigen
    Given ein unbestätigtes Konto mit gültigem Bestätigungslink
    When der Inhaber den Link öffnet
    Then ist das Konto bestätigt

  Scenario: Bestätigungslink ist abgelaufen oder verändert
    Given ein ungültiger Bestätigungslink
    When der Link geöffnet wird
    Then bleibt das Konto unbestätigt

  Scenario: Bestätigungsnachricht erneut anfordern
    When jemand für eine unbekannte Adresse eine neue Bestätigungsnachricht anfordert
    Then lautet die Rückmeldung wie bei einem unbestätigten Konto
    And an die unbekannte Adresse geht keine Nachricht
