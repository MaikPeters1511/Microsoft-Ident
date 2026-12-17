Feature: Datenexport

  Scenario: Eigene Daten herunterladen
    Given ein Konto mit Passkey, Anzeigename, Nachrichtenverlauf und Einträgen im Admin-Protokoll
    When der Inhaber den Export anfordert
    Then erhält er eine JSON-Datei mit seinen Daten
    And sie nennt den Passkey, die Protokolleinträge und den Nachrichtenverlauf

  Scenario: Export enthält keine Geheimnisse
    Given ein Konto mit Passwort, zweitem Faktor, Wiederherstellungscodes und Passkey
    When der Inhaber den Export anfordert
    Then enthält die Datei weder Hash noch Schlüssel, Codes, Stempel oder fremde Kennungen

  Scenario: Export ohne starke Anmeldung
    Given ein Konto mit Passkey, das für den Export nur mit Passwort angemeldet ist
    When der Inhaber den Export anfordert
    Then wird der Export abgelehnt

  Scenario: Export ohne Anmeldung
    When jemand ohne Sitzung den Export anfordert
    Then wird der Export als nicht angemeldet abgelehnt

  Scenario: Fremde Daten
    Given zwei Konten mit eigenen Daten
    When das erste Konto den Export anfordert
    Then enthält die Datei nichts vom zweiten Konto

  Scenario: Antwort wird nicht zwischengespeichert
    Given ein Konto mit Anzeigename
    When der Inhaber den Export anfordert
    Then ist die Antwort als Datei gekennzeichnet
    And sie ist von der Zwischenspeicherung ausgenommen
