Feature: Wählbare Themes

  Scenario: Gewähltes Theme folgt dem Konto
    Given ein angemeldeter Inhaber wählt das Theme "berry"
    When der Inhaber sich auf einem anderen Gerät anmeldet
    Then nennt sein Konto das Theme "berry"

  Scenario: Neues Konto übernimmt das aktive Theme
    When ein Besucher sich mit aktivem Theme "sunset" registriert, bestätigt und anmeldet
    Then nennt sein Konto das Theme "sunset"

  Scenario: Konto ohne eigene Theme-Wahl
    When ein Besucher sich ohne Angabe eines Themes registriert, bestätigt und anmeldet
    Then nennt sein Konto das Theme "aurora"

  Scenario: Unbekanntes Theme
    Given ein angemeldeter Inhaber wählt das Theme "forest"
    When für sein Konto das Theme "neon" gespeichert werden soll
    Then wird dies als ungültige Einstellung abgelehnt
    And nennt sein Konto das Theme "forest"
