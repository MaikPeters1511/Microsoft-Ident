Feature: Nachrichtenverlauf

  Scenario: Zugestellte Nachricht erscheint im Verlauf
    Given ein Konto, dem eine Nachricht zugestellt wurde
    When der Verlauf des Kontos gelesen wird
    Then nennt er Art und Zeitpunkt der Nachricht

  Scenario: Verlauf enthält keine Inhalte
    When der Aufbau des Verlaufs gelesen wird
    Then besteht er nur aus Konto, Art und Zeitpunkt

  Scenario: Verlauf endet mit dem Konto
    Given ein Konto mit Verlauf, dessen Löschzeitpunkt erreicht ist
    When das Konto gelöscht wurde
    Then bleibt kein Eintrag des Verlaufs übrig
