Feature: Konto löschen

  Scenario: Löschung beantragen
    Given ein Konto mit zwei angemeldeten Geräten
    When der Inhaber auf dem ersten Gerät die Löschung beantragt
    Then ist das erste Gerät abgemeldet
    And auch das zweite Gerät ist innerhalb von 1 Minute abgemeldet
    And die Löschung ist für den Tag in 14 Tagen vorgemerkt
    And der Inhaber erhält eine Nachricht mit dem Zeitpunkt und dem Weg zum Widerruf

  Scenario: Antrag ohne starke Anmeldung
    Given ein Konto mit Passkey, das nur mit Passwort angemeldet ist
    When der Inhaber die Löschung beantragt
    Then wird der Antrag abgelehnt
    And es ist keine Löschung vorgemerkt

  Scenario: Antrag ohne Anmeldung
    When jemand ohne Sitzung die Löschung beantragt
    Then wird die Anfrage als nicht angemeldet abgelehnt

  Scenario: Anmelden in der Löschfrist
    Given ein Konto mit Passkey, dessen Löschung beantragt ist
    When jemand sich mit dem richtigen Passwort anmeldet
    And jemand sich mit dem Passkey anmeldet
    Then wird die Anmeldung mit Passwort abgelehnt
    And die Ablehnung gleicht der bei einem falschen Passwort
    And die Anmeldung mit Passkey wird abgelehnt

  Scenario: Zurückgesetztes Passwort hebt die Löschfrist nicht auf
    Given ein Konto, dessen Löschung beantragt ist
    When der Inhaber sein Passwort zurücksetzt und sich mit dem neuen anmelden will
    Then wird die Anmeldung abgelehnt

  Scenario: Entsperren hebt die Löschfrist nicht auf
    Given ein Konto, dessen Löschung beantragt ist
    When ein Administrator das Konto sperrt und wieder entsperrt
    Then bleibt die Löschung vorgemerkt
    And das Konto lässt sich nicht anmelden

  Scenario: Löschung widerrufen
    Given ein Konto, dessen Löschung beantragt ist
    When der Inhaber den Widerrufslink öffnet und sein Passwort eingibt
    Then ist die Löschung aufgehoben
    And der Inhaber kann sich wieder anmelden
    And frühere Sitzungen bleiben beendet
    And der Inhaber erhält eine Nachricht über den Widerruf

  Scenario: Widerrufslink ohne richtiges Passwort
    Given ein Konto, dessen Löschung beantragt ist
    When jemand den Link mit einem falschen Passwort verwendet
    Then bleibt die Löschung vorgemerkt
    And der Fehlversuch zählt zur automatischen Sperre

  Scenario: Link zweimal verwendet
    Given ein Konto, dessen Löschung beantragt ist
    When der Inhaber den Widerrufslink öffnet und sein Passwort eingibt
    And der Inhaber den Link erneut verwendet
    Then wird der erneut verwendete Link abgelehnt

  Scenario: Link nach dem Zeitpunkt
    Given ein Konto, dessen Löschung beantragt ist
    And das Konto ist inzwischen gelöscht
    When der Widerrufslink verwendet wird
    Then wird der Link abgelehnt wie ein ungültiger

  Scenario: Link verändert
    Given ein Konto, dessen Löschung beantragt ist
    When ein veränderter Link verwendet wird
    Then wird der Link abgelehnt wie ein ungültiger
    And die Löschung bleibt vorgemerkt

  Scenario: Konto wird gelöscht
    Given ein Konto mit Passkey und zweitem Faktor, dessen Löschzeitpunkt erreicht ist
    When der Dienst die fälligen Löschungen verarbeitet
    Then existiert das Konto samt Passkeys und Rollen nicht mehr

  Scenario: Abschlussnachricht
    Given ein Konto, dessen Löschzeitpunkt erreicht ist
    When der Dienst die fälligen Löschungen verarbeitet
    Then erhält die bisherige Adresse eine Nachricht, dass das Konto gelöscht wurde
    And die Nachricht enthält keinen Link und keine Kontodaten

  Scenario: Admin-Protokoll bleibt
    Given ein Konto mit Einträgen im Admin-Protokoll, dessen Löschzeitpunkt erreicht ist
    When der Dienst die fälligen Löschungen verarbeitet
    Then bleiben die Einträge im Admin-Protokoll unverändert erhalten

  Scenario: Adresse wieder frei
    Given ein Konto, dessen Löschzeitpunkt erreicht ist
    When der Dienst die fälligen Löschungen verarbeitet
    And sich jemand mit derselben Adresse registriert
    Then entsteht ein neues Konto ohne Verbindung zum alten

  Scenario: Nachholen nach Ausfall
    Given ein Konto, dessen Löschzeitpunkt schon länger überschritten ist
    When der Dienst die fälligen Löschungen verarbeitet
    Then existiert das Konto nicht mehr

  Scenario: Noch nicht fälliges Konto bleibt
    Given ein Konto, dessen Löschung beantragt ist
    When der Dienst mehrmals gelaufen ist
    Then bleibt das Konto unverändert
