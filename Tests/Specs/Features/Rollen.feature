Feature: Rollen

  Scenario: Neues Konto erhält Standardrolle
    Given ein neu bestätigtes Konto ohne besondere Rechte
    Then besitzt es nur die Rolle "User"

  Scenario: Ersten Administrator bestimmen
    Given das konfigurierte Konto wurde mit zweitem Faktor eingerichtet und die Anwendung neu gestartet
    Then besitzt der erste Administrator die Rollen "User" und "Administrator"
    And die Vergabe durch die Anwendung ist protokolliert

  Scenario: Nachricht an den ersten Administrator
    Given das konfigurierte Konto wurde mit zweitem Faktor eingerichtet und die Anwendung neu gestartet
    Then erhält der erste Administrator die Nachricht "Du bist der erste Administrator" mit seinen Anmeldeverfahren
