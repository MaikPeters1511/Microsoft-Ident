Feature: Registrierung

  Scenario: Neues Konto registrieren
    Given zur Adresse existiert kein Konto
    When ein Besucher sich mit gültiger Adresse und gültigem Passwort registriert
    Then wird die Registrierung angenommen
    And eine Nachricht "Bitte bestätige dein Konto" kommt an

  Scenario Outline: Adresse mit Sonderzeichen
    When ein Besucher sich mit einer Adresse beginnend mit "<anfang>" registriert
    Then wird die Registrierung angenommen
    And eine Nachricht "Bitte bestätige dein Konto" kommt an

    Examples:
      | anfang  |
      | o'brien |
      | jürgen  |
      | a&b     |

  Scenario: Adresse ist bereits registriert
    Given zur Adresse existiert ein Konto
    When ein Besucher sich erneut mit dieser Adresse registriert
    Then wird die Registrierung angenommen
    And eine Nachricht "Registrierungsversuch mit deiner Adresse" kommt an

  Scenario: Passwort ist zu kurz
    When ein Besucher sich mit einem Passwort unter 12 Zeichen registriert
    Then wird die Registrierung wegen "password.tooShort" abgelehnt
    And an die Adresse geht keine Nachricht

  Scenario: E-Mail-Adresse ist ungültig
    When ein Besucher sich mit einer ungültigen Adresse registriert
    Then wird die Registrierung wegen "email.invalid" abgelehnt

  Scenario: Die Antwort wartet nicht auf die Kontoanlage
    Given Konten können gerade nicht gespeichert werden
    When ein Besucher sich währenddessen mit gültiger Adresse und gültigem Passwort registriert
    Then wird die Registrierung angenommen, ohne auf das Speichern zu warten
    And die Bestätigungsnachricht kommt an, sobald wieder gespeichert werden kann
