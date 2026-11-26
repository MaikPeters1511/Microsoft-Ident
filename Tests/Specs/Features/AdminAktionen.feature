Feature: Administrative Aktionen

  Scenario: Rolle vergeben
    Given ein Administrator und ein angemeldetes Zielkonto mit Passkey
    When er dem Zielkonto die Administratorrolle gibt
    Then besitzt das Zielkonto die Rolle "Administrator"
    And die Aktion "GrantAdministrator" ist mit Akteur und Ziel protokolliert
    And das Zielkonto erhält die Nachricht "Du bist jetzt Administrator"

  Scenario: Konto sperren
    Given ein Administrator und ein angemeldetes Zielkonto mit Passkey
    When er das Zielkonto sperrt
    Then endet die Sitzung des Zielkontos
    And weder Passwort noch Passkey ermöglichen dem Zielkonto eine Anmeldung
    And das Zielkonto erhält die Nachricht "Dein Konto wurde gesperrt"

  Scenario: Sperre übersteht Wiederherstellung
    Given ein Administrator und ein gesperrtes Zielkonto
    When das Passwort des Zielkontos zurückgesetzt wird
    Then bleibt das Zielkonto gesperrt

  Scenario: Konto entsperren
    Given ein Administrator und ein gesperrtes Zielkonto mit automatischer Sperre
    When er das Zielkonto entsperrt
    Then kann sich das Zielkonto wieder mit Passwort anmelden

  Scenario: 2FA zurücksetzen
    Given ein Administrator und ein angemeldetes Zielkonto mit 2FA
    When er die 2FA des Zielkontos zurücksetzt
    Then sind 2FA und Wiederherstellungscodes des Zielkontos entfernt
    And endet die Sitzung des Zielkontos
    And das Zielkonto erhält die Nachricht "Zwei-Faktor-Authentifizierung zurückgesetzt"

  Scenario: Aktion gegen sich selbst
    Given ein angemeldeter Administrator mit 2FA
    When er sich selbst sperren, die Rolle entziehen und die 2FA zurücksetzen will
    Then wird jede dieser Aktionen abgelehnt

  Scenario: Letzter Administrator
    Given 5 Paare angemeldeter Administratoren
    When sich in jedem Paar beide gleichzeitig die Rolle entziehen
    Then bleibt in jedem Paar genau ein Administrator

  Scenario: Bestätigung erneut senden
    Given ein Administrator und ein unbestätigtes Zielkonto
    When er die Bestätigung erneut senden lässt
    Then erhält das Zielkonto eine zweite Bestätigungsnachricht

  Scenario: Rolle ohne zweiten Faktor
    Given ein Administrator und ein bestätigtes Zielkonto
    When er dem Zielkonto ohne zweiten Faktor die Rolle geben will
    Then wird die Aktion mit dem Grund "admin.no_strong_factor" abgelehnt

  Scenario: Beförderung beendet Sitzungen
    Given ein Administrator und ein angemeldetes Zielkonto mit Passkey
    When er dem Zielkonto die Administratorrolle gibt
    Then endet die Sitzung des Zielkontos
    And die Beförderungsnachricht nennt 1 Passkey und keine 2FA

  Scenario: 2FA eines Administrators ohne Passkey zurücksetzen
    Given ein Administrator und ein anderer Administrator nur mit 2FA
    When er dessen 2FA zurücksetzen will
    Then wird die Aktion mit dem Grund "admin.target_last_factor" abgelehnt
    And nach dem Entzug der Rolle gelingt das Zurücksetzen

  # Eine während der Sperre doch entstandene Sitzung darf nach dem Entsperren nicht wieder gelten.
  Scenario: Entsperren verwirft Sitzungsstände aus der Sperrzeit
    Given ein Administrator und ein gesperrtes Zielkonto
    When er das Zielkonto entsperrt und sich dabei der Sitzungsstand ändert
    Then besitzt das Zielkonto die Rolle "User"
