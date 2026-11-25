Feature: Benutzerverwaltung

  Scenario: Konto suchen
    Given ein Administrator und 21 Konten mit gemeinsamem Namensteil
    When er nach diesem Namensteil sucht
    Then sieht er 20 Konten auf der ersten und 1 Konto auf der zweiten Seite
    And Platzhalterzeichen in der Suche finden nichts zusätzlich

  Scenario: Kontodetails ansehen
    Given ein Administrator und ein Konto mit 2FA und Passkey
    When er das Konto öffnet
    Then sieht er Status und Rollen, aber keine Geheimnisse
