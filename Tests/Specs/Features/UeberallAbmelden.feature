Feature: Überall abmelden

  Scenario: Überall abmelden beendet jede Sitzung
    Given ein Konto ist auf zwei Geräten angemeldet
    When der Inhaber sich auf dem ersten Gerät überall abmeldet
    Then ist das erste Gerät sofort abgemeldet
    And das zweite Gerät ist innerhalb von 1 Minute abgemeldet

  Scenario: Beendete Sitzung kann nichts mehr ändern
    Given ein Konto ist auf zwei Geräten angemeldet
    When der Inhaber sich überall abmeldet und das zweite Gerät sofort etwas ändern will
    Then wird die Änderung des zweiten Geräts abgelehnt

  Scenario: Anmeldeverfahren bleiben nach dem Abmelden erhalten
    Given ein angemeldetes Konto mit zweitem Faktor und Passkey
    When dieses Konto sich überall abmeldet
    Then gelingt die Anmeldung mit Passwort und demselben zweiten Faktor
    And die Anmeldung mit dem vorhandenen Passkey gelingt

  Scenario: Begonnene Anmeldung verfällt
    Given auf einem zweiten Gerät ist der zweite Faktor noch offen
    When der Inhaber sich auf dem ersten Gerät überall abmeldet
    Then beginnt auf dem zweiten Gerät mit einem gültigen Code keine Sitzung

  Scenario: Link zum Zurücksetzen verfällt mit
    Given ein angemeldetes Konto mit einem unbenutzten Link zum Zurücksetzen
    When dieses Konto sich überall abmeldet
    Then wird der unbenutzte Link abgelehnt

  Scenario: Nachricht über das Abmelden auf allen Geräten
    Given ein Konto ist auf zwei Geräten angemeldet
    When der Inhaber sich auf dem ersten Gerät überall abmeldet
    Then erhält er die Nachricht "Du wurdest überall abgemeldet"

  Scenario: Andere Konten bleiben angemeldet
    Given zwei angemeldete Konten
    When das erste Konto sich überall abmeldet
    Then bleibt das zweite Konto angemeldet

  Scenario: Überall abmelden ohne Anmeldung
    When jemand ohne Sitzung überall abmelden aufruft
    Then wird der Aufruf als nicht angemeldet abgelehnt
