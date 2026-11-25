Feature: Schutz der Anmeldeverfahren von Administratoren

  Scenario: Passwort allein ändert keine Anmeldeverfahren
    Given ein Administrator mit Passkey, der nur mit Passwort angemeldet ist
    When er Passkeys und 2FA ändern will
    Then wird jede Änderung wegen fehlender starker Anmeldung abgelehnt
    And er besitzt weiterhin genau einen Passkey ohne 2FA

  Scenario: Gewöhnliche Konten bleiben unberührt
    Given ein gewöhnliches Konto mit Passkey, das nur mit Passwort angemeldet ist
    When es einen weiteren Passkey-Vorgang beginnt
    Then wird der Vorgang angenommen
