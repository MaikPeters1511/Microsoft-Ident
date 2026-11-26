Feature: Passwort-Wiederherstellung

  Scenario: Wiederherstellung anfordern
    Given ein bestätigtes Konto
    When jemand für eine unbekannte und für diese Adresse die Wiederherstellung anfordert
    Then ist die Rückmeldung gleich
    And nur das vorhandene Konto erhält einen Link

  Scenario: Passwort zurücksetzen
    Given eine gültige Sitzung und ein gültiger Wiederherstellungslink
    When der Inhaber ein gültiges neues Passwort setzt
    Then gilt nur noch das neue Passwort
    And bestehende Sitzungen enden
    And der Inhaber wird benachrichtigt

  Scenario: Link abgelaufen oder bereits verwendet
    Given ein bereits verwendeter Wiederherstellungslink
    When der Link erneut benutzt wird
    Then bleibt das Passwort unverändert

  Scenario: Vorab belegte Adresse zurückholen
    Given ein unbestätigtes Konto, das eine fremde Person angelegt hat
    When der Inhaber der Adresse das Passwort zurücksetzt
    Then ist das Konto bestätigt und nur sein neues Passwort gilt

  Scenario: Wiederholte Anforderung einer Nachricht
    Given ein bestätigtes Konto
    When fünfmal nacheinander die Wiederherstellung für seine Adresse angefordert wird
    Then ist jede der fünf Antworten gleich
    And das Konto erhält drei Nachrichten
