Feature: Anmeldung mit zweitem Faktor

  Scenario: Anmeldung mit App-Code
    Given ein abgemeldetes Konto mit 2FA
    When er richtiges Passwort und gültigen Code eingibt
    Then beginnt für ihn eine Sitzung

  Scenario: Passwort ohne zweiten Faktor
    Given ein abgemeldetes Konto mit 2FA
    When er nur das richtige Passwort eingibt
    Then sind keine geschützten Inhalte erreichbar

  Scenario: Wiederherstellungscode verwenden
    Given ein abgemeldetes Konto mit 2FA
    When er einen Wiederherstellungscode anstelle des App-Codes eingibt
    Then beginnt für ihn eine Sitzung
    And derselbe Wiederherstellungscode wirkt kein zweites Mal

  Scenario: Ein App-Code gilt nur einmal
    Given ein abgemeldetes Konto mit 2FA
    When er sich mit einem App-Code anmeldet, abmeldet und denselben Code erneut eingibt
    Then sind keine geschützten Inhalte erreichbar

  Scenario: Ein benutzter App-Code gilt auch abgewandelt nicht
    Given ein abgemeldetes Konto mit 2FA
    When ein benutzter App-Code in anderen Schreibweisen erneut eingegeben wird
    Then wird jede Schreibweise abgelehnt

  Scenario: Ein früher benutzter App-Code gilt auch nach einem späteren nicht
    Given ein abgemeldetes Konto mit 2FA
    When er sich nacheinander mit zwei App-Codes anmeldet und dann den ersten erneut eingibt
    Then wird jede Schreibweise abgelehnt

  Scenario: Falsche Codes
    Given ein abgemeldetes Konto mit 2FA
    When nach richtigem Passwort 5 falsche Codes eingegeben werden
    Then hilft auch der richtige Code nicht mehr
    And er wird über "Dein Konto ist vorübergehend gesperrt" benachrichtigt

  Scenario: Zurückgesetztes Passwort umgeht 2FA nicht
    Given ein abgemeldetes Konto mit 2FA
    When das Passwort zurückgesetzt und mit dem neuen angemeldet wird
    Then wird weiterhin der zweite Faktor verlangt

  Scenario: Eine Kontoänderung verwirft den offenen zweiten Schritt
    Given ein abgemeldetes Konto mit 2FA
    When er das richtige Passwort eingibt, das Passwort zurückgesetzt wird und er dann den App-Code eingibt
    Then sind keine geschützten Inhalte erreichbar
