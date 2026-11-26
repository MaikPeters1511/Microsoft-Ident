Feature: Anmeldung mit Passkey

  Scenario: Erfolgreiche Passkey-Anmeldung
    Given ein abgemeldetes Konto mit Passkey
    When der Inhaber sich mit diesem Passkey anmeldet
    Then ist er per Passkey angemeldet

  Scenario: Passkey wurde gelöscht
    Given ein abgemeldetes Konto, dessen Passkey gelöscht wurde
    When jemand sich mit dem gelöschten Passkey anmeldet
    Then entsteht keine Passkey-Sitzung

  Scenario Outline: Anmeldevorgang abgelaufen oder bereits verwendet
    Given ein abgemeldetes Konto mit Passkey <zaehler>
    When eine bereits eingelöste Antwort samt Cookie erneut eingereicht wird
    Then entsteht keine Passkey-Sitzung

    Examples:
      | zaehler     |
      | mit Zähler  |
      | ohne Zähler |

  Scenario: Gleichzeitig eingespielte Antworten ergeben nur eine Sitzung
    Given ein abgemeldetes Konto mit Passkey ohne Zähler
    When dieselbe Antwort 10-mal gleichzeitig eingereicht wird
    Then entsteht genau eine Sitzung

  Scenario: Antwort ohne vorherigen Anmeldevorgang
    Given ein abgemeldetes Konto mit Passkey
    When eine Antwort ohne passenden Anmeldevorgang eingereicht wird
    Then entsteht keine Passkey-Sitzung

  Scenario: Fremde Herkunft
    Given ein abgemeldetes Konto mit Passkey
    When eine Antwort von einer fremden Origin eingereicht wird
    Then entsteht keine Passkey-Sitzung

  Scenario: Ohne Benutzerverifikation
    Given ein abgemeldetes Konto mit Passkey
    When der Authenticator den Benutzer nicht verifiziert
    Then entsteht keine Passkey-Sitzung

  Scenario: Passkey bei aktivierter 2FA
    Given ein abgemeldetes Konto mit Passkey und aktivierter 2FA
    When der Inhaber sich mit diesem Passkey anmeldet
    Then ist er per Passkey angemeldet

  Scenario: Automatische Sperre blockiert Passkeys nicht
    Given ein abgemeldetes Konto mit Passkey
    And 5 falsche Passwörter wurden für dieses Konto eingegeben
    When der Inhaber sich mit diesem Passkey anmeldet
    Then ist er per Passkey angemeldet

  Scenario: Ein Passkey-Vorgang ist kein offener zweiter Faktor
    Given ein abgemeldetes Konto mit Passkey und aktivierter 2FA
    When nur ein Passkey-Vorgang begonnen und dann ein App-Code eingereicht wird
    Then entsteht keine Passkey-Sitzung

  Scenario: Passkey-Anmeldung mit einer inzwischen widerrufenen Sitzung
    Given eine angemeldete Person hat eine Passkey-Anmeldung begonnen
    And ihre bisherige Sitzung wird widerrufen
    When sie die Passkey-Anmeldung abschließt
    Then ist er per Passkey angemeldet

  # Eine abgelehnte alte Sitzung darf nur sich selbst beenden. Abmelden verwirft weiterhin alles.
  Scenario: Abmelden verwirft einen begonnenen Passkey-Vorgang
    Given eine angemeldete Person hat eine Passkey-Anmeldung begonnen
    When sie sich abmeldet und dann die Passkey-Anmeldung abschließt
    Then entsteht keine Passkey-Sitzung
