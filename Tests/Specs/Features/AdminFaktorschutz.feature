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

  Scenario: Letzter zweiter Faktor eines Administrators
    Given ein stark angemeldeter Administrator mit genau einem Passkey
    When er diesen Passkey löschen will
    Then wird dies wegen des letzten Faktors abgelehnt
    And er besitzt weiterhin genau einen Passkey ohne 2FA

  Scenario: Gleichzeitiges Entfernen beider Faktoren
    Given 5 stark angemeldete Administratoren mit Passkey und 2FA
    When jeder gleichzeitig seinen Passkey löscht und seine 2FA deaktiviert
    Then gelingt je Konto höchstens eine der beiden Anfragen
    And jeder dieser Administratoren behält einen zweiten Faktor
