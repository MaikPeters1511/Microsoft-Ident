Feature: Sitzung und geschützte Bereiche

  Scenario: Zugriff ohne Sitzung
    Given keine Sitzung
    When ein Besucher die Profildaten abruft
    Then werden keine Kontodaten ausgeliefert

  Scenario: Abmelden
    Given eine gültige Sitzung
    When der Inhaber sich abmeldet
    Then sind geschützte Inhalte nicht mehr erreichbar
