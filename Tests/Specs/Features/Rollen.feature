Feature: Rollen

  Scenario: Neues Konto erhält Standardrolle
    Given ein neu bestätigtes Konto ohne besondere Rechte
    Then besitzt es nur die Rolle "User"

  Scenario: Ersten Administrator bestimmen
    Given das als erster Administrator konfigurierte Konto wurde bestätigt
    Then besitzt der erste Administrator die Rollen "User" und "Administrator"
    And die Vergabe durch die Anwendung ist protokolliert
