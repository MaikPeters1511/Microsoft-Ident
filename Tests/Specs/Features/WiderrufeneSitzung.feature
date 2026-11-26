Feature: Widerrufene Sitzungen

  # Ergänzt "Sitzungen enden": Auch bevor die Sitzung das nächste Mal geprüft wird,
  # darf sie nichts mehr ändern und sich vor allem nicht selbst erneuern.
  Scenario: Nach dem Zurücksetzen ändert die alte Sitzung nichts mehr
    Given eine frische Sitzung und ein bereitliegender Wiederherstellungslink
    When das Passwort zurückgesetzt wird und die alte Sitzung sofort Änderungen versucht
    Then wird jede dieser Änderungen als nicht angemeldet abgelehnt
    And die alte Sitzung bleibt auch später ungültig
