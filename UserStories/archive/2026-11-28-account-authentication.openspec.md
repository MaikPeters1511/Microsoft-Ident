# Change: Anwendungsgrundgerüst mit Konto, Anmeldung, 2FA, Profil und Administration

> **Status:** archived (abgenommen am 2026-11-28; Requirements in [account-authentication](../specs/account-authentication.openspec.md), [user-profile](../specs/user-profile.openspec.md) und [user-administration](../specs/user-administration.openspec.md))
> Ablage: `UserStories/archive/2026-11-28-account-authentication.openspec.md`

## 1. Proposal (Why & What)
- **Why:** Es gibt noch keine Anwendung. Benötigt wird eine lauffähige Basis, in der sich Personen sicher registrieren und anmelden können, mit Passkey oder Passwort.
- **What Changes:**
  - Aspire-17-Solution mit API (.NET 11), Angular-22-Frontend (Bootstrap 6 Alpha, DE/EN), PostgreSQL und lokalem Mailserver (Mailpit)
  - Registrierung mit E-Mail-Bestätigung, Anmeldung, Abmeldung, Passwort-Wiederherstellung
  - Passkeys hinzufügen, anzeigen, umbenennen, löschen und zur Anmeldung nutzen
  - Zwei-Faktor-Authentifizierung (2FA) per Authenticator-App mit Wiederherstellungscodes
  - Profilseite mit Einstellungen (Anzeigename, Sprache, Theme, Passwort, 2FA, Passkeys)
  - Rollen **Benutzer** und **Administrator** sowie eine Admin-Oberfläche zur Benutzerverwaltung
  - Sprachumschaltung (DE/EN) und Theme-Umschaltung (Hell, Dunkel, System)
- **Impact:** Neue Capabilities `account-authentication`, `user-profile` und `user-administration`, Bounded Context **Identity & Access**, alle Layer.
- **Nicht enthalten:** Anlegen eigener Rollen und feingranulare Berechtigungen, Anlegen oder Löschen von Konten durch Administratoren, Ansicht des Protokolls in der Oberfläche, 2FA per SMS oder E-Mail, „diesem Gerät vertrauen“, Entra ID und Social Login, Änderung der E-Mail-Adresse, Kontolöschung, Profilbild, Qdrant/KI, Produktions-Deployment, CI/CD-Pipeline, Versand an echte Postfächer.

**Begriffe (Ubiquitous Language):** *Konto*, *bestätigtes Konto*, *Sitzung*, *starke Anmeldung* (Passkey oder Passwort mit zweitem Faktor), *Passkey*, *zweiter Faktor*, *Wiederherstellungscode*, *Wiederherstellung*, *Rolle*, *automatische Sperre* (nach Fehlversuchen), *administrative Sperre*.

## 2. User Stories
- Als Besucher möchte ich ein Konto anlegen und meine E-Mail-Adresse bestätigen, damit ich die Anwendung nutzen kann.
- Als Kontoinhaber möchte ich mich mit Passkey oder Passwort anmelden und wieder abmelden.
- Als Kontoinhaber möchte ich meine Passkeys verwalten, damit ich bestimme, welche Geräte Zugang haben.
- Als Kontoinhaber möchte ich ein vergessenes Passwort zurücksetzen, damit ich wieder Zugang erhalte.
- Als Kontoinhaber möchte ich einen zweiten Faktor einrichten, damit mein Passwort allein nicht genügt.
- Als Kontoinhaber möchte ich auf einer Profilseite meine Einstellungen verwalten, einschließlich Sprache und Theme.
- Als Administrator möchte ich Konten finden, Rollen vergeben, Konten sperren und einen verlorenen zweiten Faktor zurücksetzen.

## 3. Requirements (Delta)

### ADDED Requirements

#### Requirement: Registrierung
Das System SHALL das Anlegen eines Kontos mit E-Mail-Adresse und Passwort ermöglichen. Das Passwort MUST mindestens 12 Zeichen lang sein; Zusammensetzungsregeln gibt es nicht. Die Antwort MUST NOT verraten, ob zu einer Adresse bereits ein Konto existiert. Jede syntaktisch gültige Adresse MUST registrierbar sein, auch mit Sonderzeichen. Eine gültige Registrierung MUST beantwortet werden, ohne auf die Prüfung, ob die Adresse vergeben ist, oder auf die Kontoanlage zu warten.

##### Scenario: Neues Konto registrieren
- **GIVEN** zur Adresse existiert kein Konto
- **WHEN** ein Besucher sich mit gültiger Adresse und gültigem Passwort registriert
- **THEN** entsteht ein unbestätigtes Konto
- **AND** eine Bestätigungsnachricht wird an die Adresse gesendet

##### Scenario: Die Antwort wartet nicht auf die Kontoanlage
- **GIVEN** das Speichern von Konten ist verzögert
- **WHEN** ein Besucher sich mit gültiger Adresse und gültigem Passwort registriert
- **THEN** wird die Registrierung sofort angenommen
- **AND** die Bestätigungsnachricht kommt an, sobald das Speichern weitergeht

##### Scenario: Adresse mit Sonderzeichen
- **WHEN** ein Besucher sich mit einer gültigen Adresse mit Apostroph oder Umlaut registriert
- **THEN** wird die Registrierung angenommen und eine Bestätigungsnachricht gesendet

##### Scenario: Adresse ist bereits registriert
- **GIVEN** zur Adresse existiert ein Konto
- **WHEN** ein Besucher sich erneut mit dieser Adresse registriert
- **THEN** erhält er dieselbe Rückmeldung wie bei einer neuen Adresse
- **AND** das bestehende Konto bleibt unverändert
- **AND** der Inhaber wird per Nachricht über den Versuch informiert

##### Scenario: Passwort ist zu kurz
- **WHEN** ein Besucher sich mit einem Passwort unter 12 Zeichen registriert
- **THEN** wird die Registrierung mit einer verständlichen Begründung abgelehnt
- **AND** es entsteht kein Konto

##### Scenario: E-Mail-Adresse ist ungültig
- **WHEN** ein Besucher sich mit einer ungültigen Adresse registriert
- **THEN** wird die Registrierung abgelehnt und es entsteht kein Konto

#### Requirement: E-Mail-Bestätigung
Das System SHALL die Anmeldung erst für bestätigte Konten zulassen. Die Bestätigung MUST sowohl den Link als auch das bei der Registrierung gewählte Passwort verlangen und MUST NOT allein durch das Öffnen des Links erfolgen. Fehlversuche MUST zur automatischen Sperre zählen. Ein Bestätigungslink MUST nach 24 Stunden ungültig sein. Eine neue Bestätigungsnachricht MUST anforderbar sein.

##### Scenario: Konto bestätigen
- **GIVEN** ein unbestätigtes Konto mit gültigem Bestätigungslink
- **WHEN** der Inhaber den Link öffnet und sein Passwort eingibt
- **THEN** ist das Konto bestätigt

##### Scenario: Link ohne richtiges Passwort
- **GIVEN** ein Konto, das eine fremde Person mit eigenem Passwort angelegt hat
- **WHEN** der Inhaber der Adresse den Link mit einem anderen Passwort verwendet
- **THEN** bleibt das Konto unbestätigt

##### Scenario: Bestätigungslink ist abgelaufen oder verändert
- **GIVEN** ein ungültiger Bestätigungslink
- **WHEN** der Link geöffnet wird
- **THEN** bleibt das Konto unbestätigt
- **AND** es wird angeboten, eine neue Nachricht anzufordern

##### Scenario: Bestätigungsnachricht erneut anfordern
- **WHEN** jemand für eine beliebige Adresse eine neue Bestätigungsnachricht anfordert
- **THEN** ist die Rückmeldung immer gleich
- **AND** nur für ein unbestätigtes Konto wird eine Nachricht gesendet

#### Requirement: Anmeldung mit Passwort
Das System SHALL bestätigten Konten die Anmeldung mit E-Mail und Passwort ermöglichen. Nach 5 Fehlversuchen in Folge (Passwort oder zweiter Faktor) MUST das Konto 15 Minuten automatisch gesperrt sein. Die Grenze MUST auch bei gleichzeitigen Anfragen gelten. Die automatische Sperre gilt für die Anmeldung mit Passwort und zweitem Faktor, nicht für Passkeys. Fehlermeldungen MUST NOT zwischen unbekannter Adresse, falschem Passwort, unbestätigtem Konto, automatischer und administrativer Sperre unterscheiden. Die Meldung MUST allgemein auf eine mögliche ausstehende Bestätigung hinweisen und das erneute Senden der Bestätigungsnachricht anbieten. Fehlgeschlagene Anmeldungen für unbekannte Adressen MUST nach derselben Zähl- und Sperrregel verarbeitet werden wie für vorhandene Konten. Von unbekannten Adressen MUST NOT der Klartext gespeichert werden. Auch die Dauer MUST NOT erkennen lassen, ob bei einer abgelehnten Anmeldung das Passwort richtig war. Jede Prüfung eines Passworts oder Codes MUST deshalb dieselbe Mindestdauer belegen, ob sie gelingt oder nicht.

##### Scenario: Erfolgreiche Anmeldung
- **GIVEN** ein bestätigtes Konto
- **AND** 2FA ist nicht aktiviert
- **WHEN** der Inhaber sich mit richtigem Passwort anmeldet
- **THEN** beginnt eine Sitzung

##### Scenario: Falsche Zugangsdaten
- **WHEN** jemand sich mit unbekannter Adresse oder falschem Passwort anmeldet
- **THEN** beginnt keine Sitzung
- **AND** die Fehlermeldung ist in beiden Fällen gleich

##### Scenario: Abgelehnte Anmeldung verrät das richtige Passwort nicht
- **GIVEN** ein unbestätigtes oder administrativ gesperrtes Konto
- **WHEN** jemand sich einmal mit falschem und einmal mit richtigem Passwort anmeldet
- **THEN** ist die Rückmeldung beide Male dieselbe
- **AND** beide Prüfungen belegen mindestens dieselbe Zeitspanne

##### Scenario: Unbestätigtes Konto
- **GIVEN** ein unbestätigtes Konto
- **WHEN** der Inhaber sich mit richtigem Passwort anmeldet
- **THEN** beginnt keine Sitzung
- **AND** die Rückmeldung ist dieselbe wie bei falschen Zugangsdaten

##### Scenario: Registrieren und Anmelden verrät nichts über vorhandene Konten
- **GIVEN** eine freie und eine bereits registrierte Adresse
- **WHEN** jemand beide mit einem selbst gewählten Passwort registriert und sich damit anmeldet
- **THEN** sind alle Rückmeldungen für beide Adressen gleich

##### Scenario: Sperre nach Fehlversuchen
- **GIVEN** 5 Fehlversuche in Folge für ein Konto
- **WHEN** innerhalb von 15 Minuten das richtige Passwort eingegeben wird
- **THEN** beginnt keine Sitzung
- **AND** der Inhaber wird per Nachricht über die Sperre informiert

##### Scenario: Wiederholte Versuche für eine unbekannte Adresse
- **WHEN** viele falsche Passwörter gleichzeitig für eine unbekannte Adresse eingehen
- **THEN** werden sie wie bei einem vorhandenen Konto verarbeitet: höchstens 5 nacheinander, danach gilt die Sperre
- **AND** die Adresse wird nicht im Klartext gespeichert

##### Scenario: Gleichzeitige Fehlversuche
- **WHEN** viele falsche Passwörter gleichzeitig für ein Konto eingehen
- **THEN** werden höchstens 5 davon geprüft, bevor die Sperre greift

#### Requirement: Sitzung und geschützte Bereiche
Das System SHALL geschützte Inhalte nur in einer gültigen Sitzung bereitstellen. Eine Sitzung MUST nach 8 Stunden Inaktivität enden und durch Abmelden beendet werden können.

##### Scenario: Zugriff ohne Sitzung
- **GIVEN** keine Sitzung
- **WHEN** ein Besucher die Profilseite aufruft
- **THEN** werden keine Kontodaten ausgeliefert
- **AND** er wird zur Anmeldung geführt und danach zurück zur Profilseite

##### Scenario: Abmelden
- **GIVEN** eine gültige Sitzung
- **WHEN** der Inhaber sich abmeldet
- **THEN** sind geschützte Inhalte nicht mehr erreichbar

##### Scenario: Anfrage ohne Schutz gegen Fälschung
- **WHEN** eine zustandsändernde Anfrage ohne gültigen Antiforgery-Nachweis eintrifft
- **THEN** wird sie abgelehnt und nichts verändert

##### Scenario: Zu viele Anfragen
- **WHEN** von einer Quelle mehr als 20 Anfragen pro Minute an die anonymen Anmeldefunktionen gestellt werden
- **THEN** werden weitere Anfragen vorübergehend abgelehnt

#### Requirement: Passkey hinzufügen
Das System SHALL angemeldeten Inhabern das Hinzufügen eines Passkeys mit Benutzerverifikation ermöglichen. Die Anmeldung MUST dafür höchstens 5 Minuten zurückliegen. Je Konto sind höchstens 10 Passkeys erlaubt.

##### Scenario: Passkey hinzufügen
- **GIVEN** eine vor weniger als 5 Minuten begonnene Anmeldung
- **WHEN** der Inhaber einen Passkey anlegt
- **THEN** erscheint der Passkey in seiner Liste

##### Scenario: Anmeldung liegt zu lange zurück
- **GIVEN** die Anmeldung liegt mehr als 5 Minuten zurück
- **WHEN** der Inhaber einen Passkey hinzufügen will
- **THEN** wird er zur erneuten Anmeldung aufgefordert

##### Scenario: Vorgang am Gerät abgebrochen
- **WHEN** der Inhaber den Gerätedialog abbricht
- **THEN** wird kein Passkey gespeichert
- **AND** er kann es erneut versuchen

##### Scenario: Höchstzahl erreicht
- **GIVEN** ein Konto mit 10 Passkeys
- **WHEN** der Inhaber einen weiteren hinzufügen will
- **THEN** wird dies mit Begründung abgelehnt

##### Scenario: Antwort gehört zu einem anderen Konto
- **WHEN** eine Passkey-Registrierung für ein anderes als das angemeldete Konto eingereicht wird
- **THEN** wird sie abgelehnt und nichts gespeichert

#### Requirement: Anmeldung mit Passkey
Das System SHALL die Anmeldung mit Passkey ohne vorherige Eingabe eines Benutzernamens ermöglichen. Die Passwort-Anmeldung MUST als Alternative sichtbar bleiben.

##### Scenario: Erfolgreiche Passkey-Anmeldung
- **GIVEN** ein Konto mit Passkey
- **WHEN** der Inhaber sich mit diesem Passkey anmeldet
- **THEN** beginnt eine Sitzung

##### Scenario: Passkey wurde gelöscht
- **GIVEN** ein auf dem Gerät vorhandener, im Konto gelöschter Passkey
- **WHEN** jemand sich damit anmeldet
- **THEN** beginnt keine Sitzung

##### Scenario: Anmeldevorgang abgelaufen oder bereits verwendet
- **WHEN** eine abgelaufene oder bereits verwendete Anmeldeantwort eingereicht wird
- **THEN** beginnt keine Sitzung

##### Scenario: Fremde Herkunft
- **WHEN** eine Anmeldeantwort von einer nicht erlaubten Origin stammt
- **THEN** beginnt keine Sitzung

##### Scenario: Passkey-Anmeldung mit einer inzwischen widerrufenen Sitzung
- **GIVEN** eine angemeldete Person hat eine Passkey-Anmeldung begonnen, und ihre bisherige Sitzung wird widerrufen
- **WHEN** sie die Passkey-Anmeldung abschließt
- **THEN** ist sie beim ersten Versuch angemeldet

##### Scenario: Gerät ohne Passkey-Unterstützung
- **GIVEN** der Browser unterstützt keine Passkeys
- **WHEN** die Anmeldeseite geöffnet wird
- **THEN** wird keine Passkey-Aktion angeboten und die Passwort-Anmeldung funktioniert

#### Requirement: Passkeys verwalten
Das System SHALL Inhabern das Auflisten, Umbenennen und Löschen ausschließlich eigener Passkeys ermöglichen. Namen MUST 1 bis 50 Zeichen lang sein. Das Löschen MUST eine Bestätigung und eine höchstens 5 Minuten alte Anmeldung verlangen. Der Inhaber MUST über hinzugefügte und gelöschte Passkeys benachrichtigt werden.

##### Scenario: Passkey umbenennen
- **GIVEN** ein eigener Passkey
- **WHEN** der Inhaber einen gültigen neuen Namen vergibt
- **THEN** zeigt die Liste den neuen Namen

##### Scenario: Ungültiger Name
- **WHEN** der Inhaber einen leeren oder zu langen Namen vergibt
- **THEN** bleibt der bisherige Name erhalten

##### Scenario: Passkey löschen
- **GIVEN** ein eigener Passkey
- **WHEN** der Inhaber das Löschen bestätigt
- **THEN** ist der Passkey entfernt, auch wenn es der letzte war
- **AND** die Passwort-Anmeldung bleibt möglich

##### Scenario: Fremder Passkey
- **WHEN** ein Inhaber einen Passkey eines anderen Kontos umbenennen oder löschen will
- **THEN** wird dies abgelehnt, ohne dessen Existenz zu bestätigen

#### Requirement: Passwort-Wiederherstellung
Das System SHALL das Zurücksetzen des Passworts über einen einmal verwendbaren, 1 Stunde gültigen Link ermöglichen. Ein erfolgreiches Zurücksetzen MUST bestehende Sitzungen innerhalb von 1 Minute beenden und eine automatische Sperre aufheben. Passkeys, 2FA und eine administrative Sperre bleiben unverändert. Die Wiederherstellung MUST auch für unbestätigte Konten möglich sein; ein erfolgreiches Zurücksetzen bestätigt die Adresse, weil es den Zugriff auf das Postfach belegt.

##### Scenario: Wiederherstellung anfordern
- **WHEN** jemand für eine beliebige Adresse die Wiederherstellung anfordert
- **THEN** ist die Rückmeldung immer gleich
- **AND** nur für ein vorhandenes Konto wird ein Link gesendet

##### Scenario: Passwort zurücksetzen
- **GIVEN** ein gültiger Link
- **WHEN** der Inhaber ein gültiges neues Passwort setzt
- **THEN** gilt nur noch das neue Passwort
- **AND** bestehende Sitzungen enden
- **AND** der Inhaber wird benachrichtigt und aufgefordert, seine Passkeys zu prüfen

##### Scenario: Vorab belegte Adresse zurückholen
- **GIVEN** ein unbestätigtes Konto, das eine fremde Person angelegt hat
- **WHEN** der Inhaber der Adresse das Passwort zurücksetzt
- **THEN** ist das Konto bestätigt und nur sein neues Passwort gilt

##### Scenario: Link abgelaufen oder bereits verwendet
- **WHEN** ein abgelaufener oder verwendeter Link benutzt wird
- **THEN** bleibt das Passwort unverändert

#### Requirement: Begrenzung von Nachrichten
Durch anonyme Anfragen ausgelöste Nachrichten MUST je Art und Empfänger auf 3 in 15 Minuten begrenzt sein. Die Antwort an die anfragende Person MUST dabei unverändert bleiben.

##### Scenario: Wiederholte Anforderung einer Nachricht
- **GIVEN** ein bestätigtes Konto
- **WHEN** fünfmal nacheinander die Passwort-Wiederherstellung für seine Adresse angefordert wird
- **THEN** ist jede der fünf Antworten gleich
- **AND** das Konto erhält drei Nachrichten

#### Requirement: 2FA einrichten und deaktivieren
Das System SHALL Kontoinhabern 2FA per Authenticator-App (TOTP) anbieten. Die Aktivierung MUST erst nach Eingabe eines gültigen Codes wirksam werden und 10 einmal verwendbare Wiederherstellungscodes einmalig anzeigen. Aktivieren, Deaktivieren und Erneuern der Codes MUST eine höchstens 5 Minuten alte Anmeldung verlangen. Der Inhaber MUST über Aktivierung, Deaktivierung und neue Codes benachrichtigt werden.

##### Scenario: 2FA aktivieren
- **GIVEN** eine aktuelle Anmeldung ohne aktivierte 2FA
- **WHEN** der Inhaber die Authenticator-App einrichtet und einen gültigen Code eingibt
- **THEN** ist 2FA aktiv
- **AND** die Wiederherstellungscodes werden einmalig angezeigt

##### Scenario: Falscher Code bei der Einrichtung
- **WHEN** der Inhaber bei der Einrichtung einen falschen Code eingibt
- **THEN** bleibt 2FA inaktiv

##### Scenario: 2FA deaktivieren
- **GIVEN** aktivierte 2FA und eine aktuelle Anmeldung
- **WHEN** der Inhaber die Deaktivierung bestätigt
- **THEN** ist 2FA inaktiv und alte Wiederherstellungscodes sind ungültig

##### Scenario: Wiederherstellungscodes erneuern
- **GIVEN** aktivierte 2FA und eine aktuelle Anmeldung
- **WHEN** der Inhaber neue Codes erzeugt
- **THEN** sind alle bisherigen Codes ungültig

#### Requirement: Anmeldung mit zweitem Faktor
Das System SHALL bei aktivierter 2FA nach dem richtigen Passwort einen gültigen App-Code oder Wiederherstellungscode verlangen, bevor eine Sitzung beginnt. Die Anmeldung mit Passkey MUST wegen der erzwungenen Benutzerverifikation ohne zusätzlichen Code auskommen.

##### Scenario: Anmeldung mit App-Code
- **GIVEN** ein Konto mit aktivierter 2FA
- **WHEN** der Inhaber richtiges Passwort und gültigen Code eingibt
- **THEN** beginnt eine Sitzung

##### Scenario: Passwort ohne zweiten Faktor
- **GIVEN** ein Konto mit aktivierter 2FA
- **WHEN** nur das richtige Passwort eingegeben wird
- **THEN** sind keine geschützten Inhalte erreichbar

##### Scenario: Wiederherstellungscode verwenden
- **GIVEN** ein unbenutzter Wiederherstellungscode
- **WHEN** der Inhaber ihn anstelle des App-Codes eingibt
- **THEN** beginnt eine Sitzung
- **AND** der Code ist danach ungültig

##### Scenario: Falsche Codes
- **WHEN** wiederholt falsche Codes eingegeben werden
- **THEN** beginnt keine Sitzung
- **AND** nach dem fünften Fehlversuch greift die automatische Sperre

##### Scenario: Passkey bei aktivierter 2FA
- **GIVEN** ein Konto mit aktivierter 2FA und Passkey
- **WHEN** der Inhaber sich mit dem Passkey anmeldet
- **THEN** beginnt eine Sitzung ohne Code-Abfrage

##### Scenario: Zurückgesetztes Passwort umgeht 2FA nicht
- **GIVEN** ein Konto mit aktivierter 2FA, dessen Passwort zurückgesetzt wurde
- **WHEN** jemand sich mit dem neuen Passwort anmeldet
- **THEN** wird weiterhin der zweite Faktor verlangt

#### Requirement: Profilseite
Das System SHALL angemeldeten Inhabern eine Profilseite bereitstellen, die E-Mail-Adresse und Rollen anzeigt und die Einstellungen Anzeigename, Sprache, Theme, Passwort, 2FA und Passkeys bündelt. Inhaber MUST ausschließlich ihr eigenes Profil sehen und ändern. Der Anzeigename ist optional und höchstens 50 Zeichen lang.

##### Scenario: Profil ansehen
- **GIVEN** eine gültige Sitzung
- **WHEN** der Inhaber sein Profil öffnet
- **THEN** sieht er seine E-Mail-Adresse, Rollen und Einstellungen

##### Scenario: Anzeigenamen ändern
- **WHEN** der Inhaber einen gültigen Anzeigenamen speichert
- **THEN** wird dieser in der Oberfläche verwendet

##### Scenario: Anzeigename zu lang
- **WHEN** der Inhaber mehr als 50 Zeichen speichern will
- **THEN** wird die Änderung abgelehnt und der bisherige Name bleibt

#### Requirement: Passwort ändern
Das System SHALL angemeldeten Inhabern das Ändern des Passworts unter Angabe des aktuellen Passworts ermöglichen. Andere Sitzungen MUST innerhalb von 1 Minute enden, und der Inhaber MUST benachrichtigt werden. Fehlversuche MUST zur automatischen Sperre zählen.

##### Scenario: Passwort ändern
- **WHEN** der Inhaber das richtige aktuelle und ein gültiges neues Passwort eingibt
- **THEN** gilt nur noch das neue Passwort
- **AND** andere Sitzungen enden, die aktuelle bleibt

##### Scenario: Aktuelles Passwort falsch
- **WHEN** das aktuelle Passwort falsch ist
- **THEN** bleibt das Passwort unverändert

#### Requirement: Sprachumschaltung
Das System SHALL alle Oberflächentexte und Nachrichten in Deutsch und Englisch bereitstellen und die Sprache zur Laufzeit umschaltbar machen. Es gilt in dieser Reihenfolge: Einstellung im Konto, lokale Wahl, Browsersprache, Deutsch. Nachrichten an bestehende Konten MUST die im Konto gespeicherte Sprache verwenden. Ein neues Konto übernimmt die bei der Registrierung aktive Sprache.

##### Scenario: Sprache als Besucher wechseln
- **GIVEN** die Oberfläche ist deutsch
- **WHEN** ein Besucher Englisch wählt
- **THEN** erscheinen alle Texte auf Englisch und die Wahl bleibt beim nächsten Besuch erhalten

##### Scenario: Sprache folgt dem Konto
- **GIVEN** im Konto ist Englisch gespeichert
- **WHEN** der Inhaber sich auf einem Gerät mit deutscher Wahl anmeldet
- **THEN** erscheint die Oberfläche auf Englisch
- **AND** Nachrichten an ihn sind englisch

#### Requirement: Theme-Umschaltung
Das System SHALL die Themes Hell, Dunkel und System anbieten, Standard ist System. Die Wahl MUST ohne Neuladen wirken, für Besucher lokal und für angemeldete Inhaber im Konto gespeichert werden. Es gilt in dieser Reihenfolge: Einstellung im Konto, lokale Wahl, System. Ein neues Konto übernimmt die bei der Registrierung aktive Wahl. Beide Darstellungen MUST die Kontrastanforderungen nach WCAG 2.2 AA anstreben.

> Die davon unabhängige Wahl von Farben und Formen (*Theme*) beschreibt [user-profile](../specs/user-profile.openspec.md). Hier ist mit „Theme“ die Darstellung gemeint.

##### Scenario: Theme wechseln
- **WHEN** ein Benutzer Dunkel wählt
- **THEN** wird die Oberfläche sofort dunkel dargestellt
- **AND** die Wahl bleibt nach dem Neuladen erhalten

##### Scenario: Systemeinstellung folgen
- **GIVEN** die Wahl System
- **WHEN** das Betriebssystem auf Dunkel wechselt
- **THEN** wechselt die Oberfläche mit

##### Scenario: Theme folgt dem Konto
- **GIVEN** im Konto ist Dunkel gespeichert
- **WHEN** der Inhaber sich auf einem anderen Gerät anmeldet
- **THEN** wird die Oberfläche dunkel dargestellt

#### Requirement: Rollen
Das System SHALL die festen Rollen Benutzer und Administrator führen. Jedes Konto MUST die Rolle Benutzer besitzen. Änderungen an Rollen MUST für laufende Sitzungen innerhalb von 1 Minute wirken. Der erste Administrator MUST per Konfiguration über seine E-Mail-Adresse bestimmt werden. Die Rolle wird beim Start der Anwendung vergeben, nur an ein bestätigtes, nicht gesperrtes Konto mit Passkey oder 2FA und nur, solange kein Administrator existiert. Bei dieser Vergabe MUST eine Nachricht mit den vorhandenen Anmeldeverfahren an das Konto gehen. Ein Standard-Administratorpasswort MUST NOT existieren.

##### Scenario: Neues Konto erhält Standardrolle
- **WHEN** ein Konto entsteht
- **THEN** besitzt es nur die Rolle Benutzer

##### Scenario: Ersten Administrator bestimmen
- **GIVEN** es gibt keinen Administrator, und das konfigurierte Konto ist bestätigt und hat einen zweiten Faktor
- **WHEN** die Anwendung startet
- **THEN** erhält es die Rolle Administrator

##### Scenario: Nachricht an den ersten Administrator
- **GIVEN** es gibt keinen Administrator, und das konfigurierte Konto ist bestätigt und hat einen zweiten Faktor
- **WHEN** die Anwendung startet
- **THEN** erhält das Konto eine Nachricht, die seine Anmeldeverfahren nennt

##### Scenario: Erster Administrator ohne zweiten Faktor
- **GIVEN** das konfigurierte Konto ist bestätigt, hat aber weder Passkey noch 2FA
- **WHEN** die Anwendung startet
- **THEN** erhält es die Rolle nicht

##### Scenario: Konfiguration nach der Ersteinrichtung
- **GIVEN** es existiert bereits ein Administrator
- **WHEN** die Anwendung mit einem anderen, vollständig eingerichteten Konto unter der konfigurierten Adresse startet
- **THEN** erhält es die Rolle Administrator nicht

#### Requirement: Zugriff auf die Administration
Das System SHALL Admin-Funktionen nur Administratoren mit starker Anmeldung gewähren (Passkey oder Passwort mit zweitem Faktor). Die Prüfung MUST serverseitig erfolgen.

##### Scenario: Benutzer ohne Admin-Rolle
- **GIVEN** eine Sitzung ohne Rolle Administrator
- **WHEN** eine Admin-Funktion aufgerufen wird
- **THEN** wird der Zugriff verweigert und keine Daten ausgeliefert

##### Scenario: Administrator ohne starke Anmeldung
- **GIVEN** ein Administrator, der sich nur mit Passwort angemeldet hat
- **WHEN** er die Administration öffnet
- **THEN** wird der Zugriff verweigert
- **AND** er wird aufgefordert, 2FA oder einen Passkey einzurichten und sich damit anzumelden

#### Requirement: Benutzerverwaltung
Das System SHALL Administratoren eine seitenweise Kontoliste mit Suche nach E-Mail oder Anzeigename sowie eine Detailansicht mit Bestätigungsstatus, Rollen, 2FA-Status, Anzahl der Passkeys und Sperren bieten. Geheimnisse wie Passwort-Hashes, 2FA-Schlüssel, Wiederherstellungscodes oder Passkey-Schlüssel MUST NOT ausgeliefert werden.

##### Scenario: Konto suchen
- **GIVEN** mehrere Konten
- **WHEN** der Administrator nach einem Teil einer Adresse sucht
- **THEN** sieht er seitenweise die passenden Konten

##### Scenario: Kontodetails ansehen
- **WHEN** der Administrator ein Konto öffnet
- **THEN** sieht er Status und Rollen, aber keine Geheimnisse

#### Requirement: Administrative Aktionen
Das System SHALL Administratoren ermöglichen, die Rolle Administrator zu vergeben und zu entziehen, Konten administrativ zu sperren und zu entsperren (hebt auch eine automatische Sperre auf), die 2FA eines Kontos zurückzusetzen und die Bestätigungsnachricht erneut zu senden. Diese Aktionen MUST eine höchstens 5 Minuten alte Anmeldung verlangen (Ausnahme: erneutes Senden), den Betroffenen benachrichtigen und mit Akteur, Ziel, Aktion und Zeitpunkt protokolliert werden. Administratoren MUST NOT sich selbst sperren, sich die Rolle entziehen oder ihre eigene 2FA über die Administration zurücksetzen. Mindestens ein bestätigter, nicht gesperrter Administrator MUST erhalten bleiben, auch bei gleichzeitigen Änderungen. Die Rolle Administrator MUST nur an Konten mit Passkey oder 2FA vergeben werden. Mit der Vergabe MUST alle Sitzungen des Kontos enden, und die Nachricht MUST die vorhandenen Anmeldeverfahren nennen. Die 2FA eines Administrators ohne Passkey MUST NOT zurückgesetzt werden.

##### Scenario: Rolle vergeben
- **WHEN** ein Administrator einem bestätigten Konto die Rolle Administrator gibt
- **THEN** besitzt es die Rolle und die Aktion ist protokolliert

##### Scenario: Rolle ohne zweiten Faktor
- **GIVEN** ein bestätigtes Konto ohne Passkey und ohne 2FA
- **WHEN** ein Administrator ihm die Rolle geben will
- **THEN** wird dies mit Begründung abgelehnt

##### Scenario: Beförderung beendet Sitzungen
- **GIVEN** ein angemeldetes Konto mit Passkey
- **WHEN** es die Rolle Administrator erhält
- **THEN** enden seine Sitzungen
- **AND** die Nachricht nennt seine Anmeldeverfahren

##### Scenario: 2FA eines Administrators ohne Passkey zurücksetzen
- **GIVEN** ein anderer Administrator mit 2FA und ohne Passkey
- **WHEN** ein Administrator dessen 2FA zurücksetzen will
- **THEN** wird dies abgelehnt, bis die Rolle entzogen ist

##### Scenario: Konto sperren
- **WHEN** ein Administrator ein anderes Konto sperrt
- **THEN** enden dessen Sitzungen innerhalb von 1 Minute
- **AND** weder Passwort noch Passkey ermöglichen eine Anmeldung

##### Scenario: Sperre übersteht Wiederherstellung
- **GIVEN** ein administrativ gesperrtes Konto
- **WHEN** sein Passwort zurückgesetzt wird
- **THEN** bleibt es gesperrt

##### Scenario: Konto entsperren
- **GIVEN** ein gesperrtes Konto
- **WHEN** ein Administrator es entsperrt
- **THEN** kann sich der Inhaber wieder anmelden

##### Scenario: 2FA zurücksetzen
- **GIVEN** ein Konto, dessen Inhaber den zweiten Faktor verloren hat
- **WHEN** ein Administrator die 2FA zurücksetzt
- **THEN** sind 2FA und Wiederherstellungscodes entfernt, Sitzungen beendet und der Inhaber benachrichtigt

##### Scenario: Aktion gegen sich selbst
- **WHEN** ein Administrator sich selbst sperren, die Rolle entziehen oder seine 2FA über die Administration zurücksetzen will
- **THEN** wird die Aktion abgelehnt

##### Scenario: Letzter Administrator
- **GIVEN** zwei Administratoren
- **WHEN** beide sich gleichzeitig gegenseitig die Rolle entziehen
- **THEN** bleibt mindestens ein Administrator erhalten

#### Requirement: Schutz der Anmeldeverfahren von Administratoren
Besitzt ein Administratorkonto einen Passkey oder 2FA, MUST das Hinzufügen und Löschen von Passkeys sowie jede Änderung an 2FA eine starke Anmeldung verlangen. Ein Administrator MUST NOT seinen letzten Passkey ohne aktive 2FA löschen oder seine 2FA ohne vorhandenen Passkey deaktivieren, auch nicht bei gleichzeitigen Anfragen.

##### Scenario: Passwort allein ändert keine Anmeldeverfahren
- **GIVEN** ein Administrator mit Passkey, der nur mit Passwort angemeldet ist
- **WHEN** er Passkeys oder 2FA ändern will
- **THEN** wird dies abgelehnt und nichts verändert

##### Scenario: Letzter zweiter Faktor eines Administrators
- **GIVEN** ein stark angemeldeter Administrator mit genau einem Faktor
- **WHEN** er diesen entfernen will
- **THEN** wird dies mit Begründung abgelehnt

#### Requirement: Startseite und Navigation
Die Startseite SHALL ohne eigenen Inhalt zur passenden Seite führen. Die Navigation MUST die aktuelle Seite sichtbar und für Hilfstechnik kennzeichnen.

##### Scenario: Startseite ohne Anmeldung
- **GIVEN** keine Sitzung
- **WHEN** ein Besucher die Startseite öffnet
- **THEN** sieht er die Anmeldeseite

##### Scenario: Startseite mit Anmeldung
- **GIVEN** eine gültige Sitzung
- **WHEN** der Benutzer die Startseite öffnet
- **THEN** sieht er sein Profil

##### Scenario: Aktive Seite in der Navigation
- **WHEN** eine Seite aus der Navigation geöffnet ist
- **THEN** ist genau ihr Eintrag als aktuelle Seite gekennzeichnet

#### Requirement: Bewegung in der Oberfläche
Automatische Bewegung SHALL schmückend und kurz sein: Sie MUST nach höchstens 5 Sekunden enden und MUST bei der Systemeinstellung "Bewegung reduzieren" entfallen.

##### Scenario: Bewegung endet von selbst
- **WHEN** die Anmeldeseite geöffnet wird
- **THEN** endet jede Bewegung spätestens nach 5 Sekunden

##### Scenario: Bewegung reduzieren
- **GIVEN** im Betriebssystem ist "Bewegung reduzieren" eingestellt
- **WHEN** die Anmeldeseite geöffnet wird
- **THEN** bewegt sich nichts

#### Requirement: Barrierefreie Oberfläche
Die Oberfläche MUST WCAG 2.2 AA anstreben und vollständig per Tastatur bedienbar sein.

##### Scenario: Registrierung und Anmeldung per Tastatur
- **WHEN** ein Benutzer ausschließlich die Tastatur verwendet
- **THEN** kann er sich registrieren und anmelden, einschließlich zweitem Faktor
- **AND** Fehler werden dem betroffenen Feld zugeordnet und angekündigt

#### Requirement: Lokale Orchestrierung
Das System SHALL mit einem einzigen Startbefehl lokal mit allen benötigten Diensten laufen. Nachrichten MUST dabei lokal abgefangen werden. Secrets MUST NOT im Repository liegen.

##### Scenario: Anwendung lokal starten
- **GIVEN** .NET 11 SDK, Node.js und laufendes Docker
- **WHEN** der AppHost gestartet wird
- **THEN** sind Datenbank, Mailserver, API und Frontend betriebsbereit
- **AND** das Dashboard zeigt ihren Zustand

### MODIFIED Requirements
Entfällt.

### REMOVED Requirements
Entfällt.

## Änderungsprotokoll
- **2026-11-28 (bei der Abnahme, vom Product Owner freigegeben):** Scenario „Die Antwort wartet nicht auf die Kontoanlage“ präzisiert (verzögertes statt unmögliches Speichern). Seit Etappe 3 wird eine mit Fehler gescheiterte Registrierung verworfen; das steht als Grenze in der dauerhaften Spec. Verhalten unverändert.
- **2026-11-25 (Security-Review):** *MODIFIED* „Registrierung“ (jede gültige Adresse), „E-Mail-Bestätigung“ (Link und Passwort; verhindert Übernahme durch Vorab-Registrierung), „Anmeldung mit Passwort“ (Grenze gilt auch parallel), „Passwort-Wiederherstellung“ (auch unbestätigte Konten).
- **2026-11-25 (Plan 6, vom Product Owner freigegeben):** *ADDED* „Schutz der Anmeldeverfahren von Administratoren“. Ohne diese Regel wäre ein Administrator mit Passkey, aber ohne 2FA, nur so gut geschützt wie sein Passwort.
- **2026-11-26 (Security-Review):** Behoben ohne Änderung der Requirements: Widerrufene Sitzungen können auch innerhalb der Prüfminute nichts mehr ändern. App-Codes gelten jetzt in jeder Schreibweise nur einmal (M2). Offene Befunde M1 und M3 würden Requirements ändern, siehe `docs/security/review-2026-11.md`.
- **2026-11-26 (Security-Review M1, vom Product Owner freigegeben):** *MODIFIED* „Anmeldung mit Passwort“: Ein unbestätigtes Konto erhält dieselbe Rückmeldung wie falsche Zugangsdaten. Der bisherige eigene Hinweis verriet über Registrieren und Anmelden, ob eine Adresse vergeben war.
- **2026-11-26 (Review M3, vom Product Owner freigegeben):** *MODIFIED* „Rollen“ (erster Administrator braucht einen zweiten Faktor und entsteht beim Start), „Administrative Aktionen“ (Rolle nur mit Faktor, Beförderung beendet Sitzungen, kein 2FA-Reset beim letzten Faktor), „Schutz der Anmeldeverfahren von Administratoren“ (letzter Faktor bleibt).
- **2026-11-27 (Security-Review M4, vom Product Owner freigegeben):** *MODIFIED* „Anmeldung mit Passwort“: Auch gelungene Prüfungen belegen die Mindestdauer. Sonst verriet die Dauer einer Ablehnung das richtige Passwort und über Registrieren und Anmelden, ob eine Adresse vergeben war.

## 4. UI/UX Requirements
- **Seiten:** Registrieren, Bestätigung, Anmelden, zweiter Faktor, Passwort vergessen, Passwort zurücksetzen, Profil (Bereiche *Allgemein*, *Darstellung & Sprache*, *Sicherheit* mit Passwort, 2FA und Passkeys), Administration (Kontoliste, Kontodetail)
- **Navigation:** Sprach- und Theme-Umschalter auf allen Seiten, auch ohne Anmeldung; Admin-Menüpunkt nur für Administratoren (rein kosmetisch, Schutz erfolgt serverseitig)
- **2FA-Einrichtung:** QR-Code, lokal im Browser erzeugt (kein externer Dienst), zusätzlich Schlüssel als Text
- **Komponenten:** Standalone Components mit Bootstrap 6; Bestätigungen (Löschen, Sperren, Zurücksetzen) als natives `<dialog>`; Theme über `data-bs-theme` (bei System ohne Attribut)
- **State:** Sitzungsstatus als Signal, vom Server abgefragt; keine Tokens oder Kontodaten im `localStorage` (Sprach- und Theme-Wahl erlaubt); gespeicherte Wahl wird vor dem ersten Rendern angewendet (kein Aufblitzen)
- **i18n / a11y:** DE/EN zur Laufzeit umschaltbar, `autocomplete="username webauthn"` für Conditional UI, `aria-live` für Statusmeldungen, Passwortmanager und Einfügen nie blockieren

## 5. API & Backend Requirements
- **Authentifizierung:** ASP.NET Core Identity, Cookie-Sitzung (HttpOnly, Secure, SameSite=Strict). Alle Endpoints `[Authorize]`, Ausnahmen explizit anonym.
- **Passkeys:** eingebaute Identity-APIs, Schema-Version 3, `ServerDomain` aus Konfiguration (lokal `localhost`), User Verification und Resident Key `required`
- **Endpoints (unter `/api/auth`):**
  - Anonym: `register`, `confirm-email`, `resend-confirmation`, `login`, `login/two-factor`, `login/recovery-code`, `forgot-password`, `reset-password`, `antiforgery`, `passkeys/request-options`, `passkeys/sign-in`
  - Angemeldet: `me`, `logout`, `passkeys` (Liste, Umbenennen, Löschen), `passkeys/creation-options`, `passkeys/register`, `two-factor` (Status, Einrichtung, Aktivieren, Deaktivieren, neue Codes), `change-password`
- **Profil:** `/api/profile` (Lesen, Anzeigename, Sprache, Theme)
- **Administration:** `/api/admin/users` (Liste, Detail, Rolle, Sperren, Entsperren, 2FA zurücksetzen, Bestätigung senden), Policy „Administrator mit starker Anmeldung“
- **Domain (DDD):** Konto, Zugangsdaten und Passkeys verwaltet ASP.NET Core Identity in der Infrastructure. Eigene Domain-Objekte nur für Regeln, die Identity nicht abdeckt (`UserId`, `PasskeyName`, `DisplayName`, `Language`, `Theme`, Passkey-Limit, Aktualität und Stärke der Anmeldung, Schutz des letzten Administrators). Keine künstlichen Aggregate.
- **Datenhaltung:** PostgreSQL, EF-Core-Migration für Identity inklusive Passkey-Tabelle, Rollen, Profileinstellungen, administrativer Sperre (eigenes Feld, getrennt von der automatischen Sperre) und Admin-Protokoll
- **Konfiguration:** `Admin:InitialEmail` über User Secrets bzw. Environment Variable

## 6. KI/AI Requirements
Entfällt.

## 7. Design (Technischer Ansatz)
```
src/
  AppHost/            Aspire 17: PostgreSQL, Mailpit (Container), API, Angular
  ServiceDefaults/    OpenTelemetry, Health Checks, Resilienz
  Api/                Web-Layer, Composition Root
  Application/        Use Cases je Feature (Vertical Slices), Wolverine-Handler, Interfaces
  Domain/             Value Objects und Regeln ohne Abhängigkeiten
  Infrastructure/     Identity, EF Core, Migrationen, SMTP
  web/                Angular 22
Tests/
  Domain.Tests/  Application.Tests/          TUnit
  Specs/                                     Reqnroll.TUnit (Scenarios aus Abschnitt 3)
  E2E/                                       Playwright mit virtuellem Authenticator
  web/                                       Angular-Unit-Tests
```
- **Eine Origin:** Der Angular-Dev-Server leitet `/api` an die API weiter. So bleiben Cookie und Relying Party einfach. HTTPS mit festem Port.
- **Nachrichten:** Versand asynchron über Wolverine, damit Antwortzeiten möglichst wenig über vorhandene Konten verraten. Dauerhafte Zustellung (Outbox) ist nicht Teil dieser Stufe.
- **Token-Laufzeiten:** getrennte Token-Provider für Bestätigung (24 h) und Wiederherstellung (1 h).
- **Sitzungsende:** Security-Stamp-Prüfintervall 1 Minute.
- **Starke Anmeldung:** Die Sitzung speichert Anmeldemethode und Zeitpunkt; Policies prüfen beides.
- **Identity-Verhalten verifizieren (per Test, nicht annehmen):** ob die Passkey-Anmeldung die 2FA-Abfrage auslöst und die automatische Sperre beachtet, sowie wie Fehlversuche beim zweiten Faktor und mit Wiederherstellungscodes gezählt werden.
- **2FA-Geheimnisse:** Schutz von TOTP-Schlüssel und Wiederherstellungscodes in der Datenbank prüfen und im Security-Review festlegen. Data-Protection-Schlüssel müssen Neustarts überstehen.
- **Letzter Administrator:** Prüfung und Änderung atomar in einer Transaktion.
- **Zeit:** `TimeProvider`, damit Abläufe und Sperren testbar sind. Zu prüfen ist, dass die verwendeten Identity-Bausteine ihn auch für Token- und Cookie-Ablauf nutzen.
- **Vor Umsetzung per ADR:** (1) Cookie-Sitzung, (2) Relying-Party-ID und Wiederherstellung, (3) i18n-Bibliothek für Laufzeitumschaltung, inklusive Prüfung der Angular-22-Verträglichkeit, (4) Bootstrap 6 Alpha, (5) Rollenmodell, starke Anmeldung und erster Administrator.
- **Risiken:** Bootstrap 6 ist Alpha (Browser ab Chrome/Edge 138, Firefox 147, Safari 26). E2E mit virtuellem Authenticator läuft nur in Chromium. Verliert der einzige Administrator seinen zweiten Faktor, seine Wiederherstellungscodes und alle Passkeys, gibt es keinen Weg über die Oberfläche (mindestens zwei Administratoren empfohlen). Die Wiederherstellung per E-Mail begrenzt das Sicherheitsniveau eines Kontos auf das des Postfachs. Das lokale Aspire CLI ist 13.6.5 und muss ggf. auf 17 aktualisiert werden. Reqnroll und mehrere NuGet-/npm-Pakete müssen heruntergeladen werden.

## 8. Tasks (Implementierungs-Checkliste)
Jede Stufe ist für sich lauffähig. Je Stufe: Scenarios als `.feature` (Red), dann TDD.
- [x] 1. ADRs schreiben
- [x] 2. Grundgerüst: Solution, AppHost, ServiceDefaults, PostgreSQL, Mailpit, leere Angular-App, Testprojekte
- [x] 3. Oberflächengerüst: Navigation, Sprach- und Theme-Umschaltung für Besucher
- [x] 4. Registrierung und E-Mail-Bestätigung
- [x] 5. Passwort-Anmeldung, Sitzung, Abmelden, geschützte Seiten, Antiforgery, Rate Limiting
- [x] 6. Passwort-Wiederherstellung
- [x] 7. Profilseite: Anzeigename, Sprache und Theme im Konto, Passwort ändern
- [x] 8. 2FA: Einrichtung, Anmeldung, Wiederherstellungscodes
- [x] 9. Passkeys: Hinzufügen, Anmelden, Verwalten
- [x] 10. Rollen, erster Administrator, Admin-Oberfläche und Protokoll
- [x] 11. i18n-, Theme-Kontrast- und Barrierefreiheitsprüfung
- [x] 12. E2E-Tests (QA), Security-Review
- [x] 13. README und OpenAPI

## 9. Acceptance Criteria (DoD)
- [x] Jedes Scenario aus Abschnitt 3 ist durch einen automatisierten Test abgedeckt und grün.
  - Korrigiert bei der Abnahme: Hier stand „Tastaturbedienung zusätzlich manuell geprüft“. Belegt ist nur eine **teilweise** Durchsicht im Browser vom 2026-11-25/26 (nicht: Passwort vergessen, Zurücksetzen, Bestätigung, zweiter Faktor), **vor** der Neugestaltung der Oberfläche. Registrierung und Anmeldung mit zweitem Faktor per Tastatur prüft ein automatischer Test. Die [manuellen Prüfungen](../../docs/manual-tests.md) sind bis auf P1 offen und wurden auf Entscheidung des Product Owners nicht zur Bedingung der Abnahme gemacht.
- [x] Backend (.NET 11, C# 15) baut ohne Warnungen; TUnit- und Reqnroll-Tests sind grün.
- [x] Angular-22-Oberfläche mit Bootstrap 6 baut; Unit-Tests sind grün.
- [x] E2E-Tests inklusive Passkey-, 2FA- und Admin-Flows sind grün.
- [x] OpenAPI-Dokument beschreibt alle Endpoints.
- [x] Keine Secrets im Repository; keine bekannten kritischen oder hohen Schwachstellen in Abhängigkeiten.
- [x] Spec ist archiviert und in `UserStories/specs/` übernommen (`account-authentication`, `user-profile`, `user-administration`).
