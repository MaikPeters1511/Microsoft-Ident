# Capability: account-authentication

> Dauerhafte Spec. Sie enthält die abgenommenen Requirements; Änderungen kommen als neue Change-Spec nach `UserStories/`.
> Quelle: [account-authentication](../archive/2026-11-28-account-authentication.openspec.md), abgenommen am 2026-11-28. Von den [manuellen Prüfungen](../../docs/manual-tests.md) war dabei nur P1 bestanden; die übrigen sind offen.
> Überall abmelden: [sign-out-everywhere](../archive/2026-12-07-sign-out-everywhere.openspec.md), abgenommen am 2026-12-07.
> Konto löschen und Datenexport: [account-deletion-export](../archive/2026-12-17-account-deletion-export.openspec.md), abgenommen am 2026-12-17.
> Profil und Darstellung stehen in [user-profile](user-profile.openspec.md), die Verwaltung in [user-administration](user-administration.openspec.md), der Zielbetrieb in [production-runtime](production-runtime.openspec.md).

**Begriffe (Ubiquitous Language):** *Konto*, *bestätigtes Konto*, *Sitzung*, *starke Anmeldung* (Passkey oder Passwort mit zweitem Faktor), *Passkey*, *zweiter Faktor*, *Wiederherstellungscode*, *Wiederherstellung*, *Rolle*, *automatische Sperre* (nach Fehlversuchen), *administrative Sperre*.

## Grenzen
- **Registrierungen liegen nur im Arbeitsspeicher,** weil sie das Passwort enthalten. Wartet das Speichern nur, wird das Konto danach angelegt. **Scheitert es mit einem Fehler oder startet die API vorher neu, ist die Registrierung verloren:** Es kommt keine Nachricht, und die Person muss sich neu registrieren. Von einer gescheiterten Registrierung erfährt der Betrieb über den Prüfbefehl der Zustellung ([production-runtime](production-runtime.openspec.md)); die Person erfährt nichts davon.
- **Überall abmelden:** Eine beendete Sitzung kann nichts mehr ändern, aber noch bis zu 1 Minute lang lesen. Wer Passwort, zweiten Faktor oder Passkey besitzt, kann sich sofort wieder anmelden; bei einem Verdacht müssen zusätzlich die Anmeldeverfahren geändert werden. Mit einem Screenreader wurde die Aktion nicht geprüft.
- **Konto löschen:** Sicherungen enthalten ein gelöschtes Konto bis zum Ablauf ihrer Aufbewahrungsfrist. Eine Wiederherstellung bringt Konten zurück, die nach der Sicherung gelöscht wurden; die Kennungen stehen im Log, einen Befehl zum erneuten Löschen gibt es nicht ([Handbuch](../../docs/betrieb/handbuch.md#löschen-und-sicherungen)). Das Admin-Protokoll behält Einträge mit der Kennung. Die Löschung geschieht bis zu 1 Stunde nach der Fälligkeit. Ein ausgeliefertes Exportdokument liegt beim Empfänger.
- Offene Befunde und Restrisiken: [Security-Review](../../docs/security/review-2026-11.md).

## Requirements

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

#### Requirement: Überall abmelden
Das System SHALL angemeldeten Inhabern anbieten, alle Sitzungen ihres Kontos zu beenden, einschließlich der aktuellen. Danach MUST jede vorher begonnene Sitzung nichts mehr ändern können und innerhalb von 1 Minute auch nicht mehr lesen. Eine begonnene, noch nicht abgeschlossene Anmeldung mit zweitem Faktor und vorher versendete Links zum Bestätigen oder Zurücksetzen MUST ungültig sein. Passwort, zweiter Faktor, Wiederherstellungscodes und Passkeys MUST unverändert bleiben, ebenso die Sitzungen anderer Konten. Der Inhaber MUST in seiner Sprache benachrichtigt werden. Die Oberfläche MUST vorher nachfragen; die Aktion MUST per Tastatur bedienbar sein.

##### Scenario: Überall abmelden beendet jede Sitzung
- **GIVEN** ein Konto ist auf zwei Geräten angemeldet
- **WHEN** der Inhaber auf einem davon „überall abmelden“ bestätigt
- **THEN** ist dieses Gerät sofort abgemeldet
- **AND** das andere ist innerhalb von 1 Minute abgemeldet

##### Scenario: Beendete Sitzung kann nichts mehr ändern
- **GIVEN** ein Konto ist auf zwei Geräten angemeldet
- **WHEN** der Inhaber sich überall abmeldet und das andere Gerät sofort etwas ändern will
- **THEN** wird die Änderung abgelehnt

##### Scenario: Anmeldeverfahren bleiben nach dem Abmelden erhalten
- **GIVEN** ein Konto mit zweitem Faktor und Passkey
- **WHEN** der Inhaber sich überall abmeldet
- **THEN** kann er sich mit Passwort und demselben zweiten Faktor oder mit seinem Passkey wieder anmelden

##### Scenario: Begonnene Anmeldung verfällt
- **GIVEN** auf einem Gerät ist nach dem richtigen Passwort der zweite Faktor noch offen
- **WHEN** der Inhaber sich auf einem anderen Gerät überall abmeldet
- **THEN** beginnt auf dem ersten Gerät mit einem gültigen Code keine Sitzung

##### Scenario: Link zum Zurücksetzen verfällt mit
- **GIVEN** ein unbenutzter Link zum Zurücksetzen des Passworts
- **WHEN** der Inhaber sich überall abmeldet
- **THEN** wird der Link abgelehnt

##### Scenario: Nachricht über das Abmelden auf allen Geräten
- **WHEN** der Inhaber sich überall abmeldet
- **THEN** erhält er eine Nachricht darüber in seiner Sprache

##### Scenario: Andere Konten bleiben angemeldet
- **GIVEN** zwei angemeldete Konten
- **WHEN** eines sich überall abmeldet
- **THEN** bleibt das andere angemeldet

##### Scenario: Überall abmelden ohne Anmeldung
- **GIVEN** keine Sitzung
- **WHEN** jemand „überall abmelden“ aufruft
- **THEN** wird die Anfrage abgelehnt

##### Scenario: Rückfrage abbrechen
- **GIVEN** die Rückfrage zu „überall abmelden“ ist offen
- **WHEN** der Inhaber abbricht
- **THEN** bleiben alle Sitzungen bestehen

#### Requirement: Löschung beantragen
Das System SHALL angemeldeten Inhabern anbieten, ihr Konto löschen zu lassen. Der Antrag MUST eine höchstens 5 Minuten alte Anmeldung verlangen, bei einem Konto mit Passkey oder 2FA eine starke, und die Oberfläche MUST vorher nachfragen. Mit dem Antrag MUST das Konto sofort ohne Sitzung und nicht mehr anmeldbar sein, und die Löschung MUST für den Zeitpunkt 14 Tage nach dem Antrag vorgemerkt werden. Der Inhaber MUST in seiner Sprache benachrichtigt werden; die Nachricht nennt den Zeitpunkt der Löschung und den Weg zum Widerruf. Ein zweiter Antrag MUST den Zeitpunkt nicht verschieben. Für ein Konto in der Löschfrist MUST jede Anmeldung, auch mit Passkey oder nach dem Zurücksetzen des Passworts, abgelehnt werden, **ohne** dass die Ablehnung erkennen lässt, dass das Konto in der Löschfrist ist. Administrative Aktionen wie Entsperren MUST die Löschfrist nicht berühren.

##### Scenario: Löschung beantragen
- **GIVEN** ein Inhaber mit einer frischen Anmeldung
- **WHEN** er die Löschung beantragt und bestätigt
- **THEN** ist er abgemeldet, und seine übrigen Sitzungen enden
- **AND** die Löschung ist für den Tag 14 Tage später vorgemerkt
- **AND** er erhält eine Nachricht mit dem Zeitpunkt und dem Weg zum Widerruf

##### Scenario: Antrag ohne frische Anmeldung
- **GIVEN** ein Inhaber, dessen Anmeldung länger als 5 Minuten zurückliegt
- **WHEN** er die Löschung beantragt
- **THEN** wird der Antrag abgelehnt, und es ändert sich nichts

##### Scenario: Antrag ohne starke Anmeldung
- **GIVEN** ein Inhaber mit Passkey, der sich nur mit Passwort angemeldet hat
- **WHEN** er die Löschung beantragt
- **THEN** wird der Antrag abgelehnt

##### Scenario: Antrag ohne Anmeldung
- **GIVEN** keine Sitzung
- **WHEN** jemand die Löschung beantragt
- **THEN** wird die Anfrage abgelehnt

##### Scenario: Rückfrage zum Löschen abbrechen
- **GIVEN** die Rückfrage zum Löschen ist offen
- **WHEN** der Inhaber abbricht
- **THEN** bleibt das Konto unverändert

##### Scenario: Anmelden in der Löschfrist
- **GIVEN** ein Konto in der Löschfrist
- **WHEN** jemand sich mit dem richtigen Passwort oder dem Passkey anmeldet
- **THEN** wird die Anmeldung abgelehnt
- **AND** die Ablehnung ist von einer falschen Anmeldung nicht zu unterscheiden

##### Scenario: Zurückgesetztes Passwort hebt die Löschfrist nicht auf
- **GIVEN** ein Konto in der Löschfrist
- **WHEN** der Inhaber sein Passwort zurücksetzt und sich anmelden will
- **THEN** wird die Anmeldung abgelehnt

##### Scenario: Zweiter Antrag verschiebt nichts
- **GIVEN** ein Konto, dessen Löschung schon vorgemerkt ist
- **WHEN** die Löschung erneut beantragt wird
- **THEN** bleibt der erste Zeitpunkt bestehen

##### Scenario: Entsperren hebt die Löschfrist nicht auf
- **GIVEN** ein Konto in der Löschfrist
- **WHEN** ein Administrator das Konto entsperrt
- **THEN** bleibt die Löschung vorgemerkt, und das Konto lässt sich nicht anmelden

#### Requirement: Löschung widerrufen
Das System SHALL dem Inhaber ermöglichen, die Löschung bis zu ihrem Zeitpunkt zu widerrufen. Der Widerruf MUST sowohl den Link aus der Nachricht als auch das Passwort des Kontos verlangen und MUST NOT allein durch das Öffnen des Links geschehen. Fehlversuche MUST zur automatischen Sperre zählen. Der Link MUST nur einmal und nur bis zum Zeitpunkt der Löschung gelten und MUST nicht in gespeicherten Nachrichten stehen. Nach dem Widerruf MUST das Konto wie vor dem Antrag nutzbar sein, und der Inhaber MUST benachrichtigt werden. Frühere Sitzungen MUST beendet bleiben.

##### Scenario: Löschung widerrufen
- **GIVEN** ein Konto in der Löschfrist mit gültigem Link
- **WHEN** der Inhaber den Link öffnet und sein Passwort eingibt
- **THEN** ist die Löschung aufgehoben
- **AND** er kann sich wieder anmelden
- **AND** er erhält eine Nachricht darüber

##### Scenario: Widerrufslink ohne richtiges Passwort
- **GIVEN** ein Konto in der Löschfrist
- **WHEN** jemand den Link mit einem falschen Passwort verwendet
- **THEN** bleibt die Löschung vorgemerkt
- **AND** der Fehlversuch zählt zur automatischen Sperre

##### Scenario: Link zweimal verwendet
- **GIVEN** ein bereits verwendeter Widerrufslink
- **WHEN** er erneut verwendet wird
- **THEN** wird er abgelehnt

##### Scenario: Link nach dem Zeitpunkt
- **GIVEN** das Konto ist gelöscht
- **WHEN** der Widerrufslink verwendet wird
- **THEN** wird er abgelehnt, ohne zu verraten, ob die Adresse je ein Konto hatte

##### Scenario: Link verändert
- **WHEN** ein veränderter Link verwendet wird
- **THEN** wird er abgelehnt

##### Scenario: Link steht nicht in gespeicherten Nachrichten
- **GIVEN** die Nachricht zur Löschung ist noch nicht zugestellt
- **WHEN** die gespeicherten Nachrichten gelesen werden
- **THEN** enthalten sie den Widerrufslink nicht

#### Requirement: Löschung durchführen
Das System SHALL ein Konto zum Zeitpunkt der Löschung endgültig löschen. Dabei MUST in einer Transaktion alles entfernt werden, was zum Konto gehört: Anmeldedaten, Passkeys, Faktoren, Wiederherstellungscodes, Rollen, Profil, Nachrichtenverlauf, die Löschfrist selbst und alle noch nicht zugestellten Nachrichten an das Konto. Scheitert ein Teil, MUST alles bestehen bleiben und der nächste Lauf es erneut versuchen. Das **Admin-Protokoll** MUST unverändert bleiben. Danach MUST eine Abschlussnachricht an die bisherige Adresse gehen, die weder Daten noch Links enthält. Die Adresse MUST danach wieder frei für eine Registrierung sein. Das Log MUST nur die Kennung, nie die Adresse nennen. Die Löschung MUST nach einem Ausfall der API nach dem Start nachgeholt werden.

##### Scenario: Konto wird gelöscht
- **GIVEN** ein Konto, dessen Löschzeitpunkt erreicht ist
- **WHEN** der Dienst die fälligen Löschungen verarbeitet
- **THEN** existiert das Konto samt Passkeys, Faktoren, Profil und Verlauf nicht mehr
- **AND** keine noch offene Nachricht an das Konto bleibt gespeichert, außer der Abschlussnachricht

##### Scenario: Abschlussnachricht
- **WHEN** ein Konto gelöscht wurde
- **THEN** erhält die bisherige Adresse in der Sprache des Kontos eine Nachricht, dass das Konto gelöscht wurde
- **AND** sie enthält keinen Link und keine Kontodaten

##### Scenario: Admin-Protokoll bleibt
- **GIVEN** ein Konto mit Einträgen im Admin-Protokoll
- **WHEN** es gelöscht wird
- **THEN** bleiben die Einträge unverändert erhalten

##### Scenario: Adresse wieder frei
- **GIVEN** ein gelöschtes Konto
- **WHEN** jemand sich mit derselben Adresse registriert
- **THEN** entsteht ein neues Konto ohne Verbindung zum alten

##### Scenario: Löschen scheitert
- **GIVEN** ein fälliges Konto und ein Fehler beim Löschen
- **WHEN** der Dienst läuft
- **THEN** bleibt das Konto vollständig erhalten und nicht anmeldbar
- **AND** der nächste Lauf versucht es erneut

##### Scenario: Nachholen nach Ausfall
- **GIVEN** ein Konto, das während eines Ausfalls der API fällig wurde
- **WHEN** die API wieder läuft
- **THEN** wird es gelöscht

##### Scenario: Log enthält keine Adresse
- **WHEN** ein Konto gelöscht wird
- **THEN** nennt das Log nur seine Kennung

##### Scenario: Noch nicht fälliges Konto bleibt
- **GIVEN** ein Konto, dessen Frist noch läuft
- **WHEN** der Dienst läuft
- **THEN** bleibt es unverändert

#### Requirement: Letzter Administrator
Das System SHALL die Löschung eines Kontos mit der Rolle Administrator ablehnen, wenn danach kein bestätigter, nicht gesperrter Administrator bliebe, auch bei gleichzeitigen Anträgen. Zum Zeitpunkt der Löschung MUST dies erneut geprüft werden; bliebe sonst kein Administrator, MUST das Konto erhalten bleiben und nicht anmeldbar sein, und der Prüfbefehl des Betriebs MUST es melden.

##### Scenario: Letzter Administrator beantragt die Löschung
- **GIVEN** ein einziger Administrator
- **WHEN** er die Löschung beantragt
- **THEN** wird der Antrag abgelehnt

##### Scenario: Zwei Administratoren beantragen gleichzeitig
- **GIVEN** zwei Administratoren
- **WHEN** beide gleichzeitig die Löschung beantragen
- **THEN** wird höchstens einer angenommen

##### Scenario: Ein weiterer Administrator ist vorhanden
- **GIVEN** zwei Administratoren
- **WHEN** einer die Löschung beantragt
- **THEN** wird der Antrag angenommen

##### Scenario: Der andere Administrator ist inzwischen weg
- **GIVEN** ein Administrator in der Löschfrist, dessen Kollege inzwischen die Rolle verloren hat
- **WHEN** seine Löschung fällig wird
- **THEN** bleibt sein Konto erhalten
- **AND** der Prüfbefehl des Betriebs meldet das

#### Requirement: Datenexport
Das System SHALL angemeldeten Inhabern einen Download ihrer gespeicherten Daten als JSON anbieten. Der Export MUST dieselbe Anmeldung verlangen wie der Antrag (höchstens 5 Minuten alt, bei einem Konto mit Passkey oder 2FA stark). Er MUST enthalten: Adresse, Anzeigename, Sprache, Darstellung und Theme, Bestätigungsstatus, Rollen, Sperren, die Passkeys (Name, Zeitpunkt der Anlage), ob ein zweiter Faktor aktiv ist, die Einträge des Admin-Protokolls, die das Konto betreffen (Aktion, Zeitpunkt, ob als Ziel oder Akteur), und den Nachrichtenverlauf. Er MUST NOT enthalten: Passwort-Hash, Schlüssel des zweiten Faktors, Wiederherstellungscodes, Passkey-Schlüssel, Sicherheitsstempel, Kennungen anderer Konten. Die Antwort MUST als Datei ausgeliefert und nicht zwischengespeichert werden. Er MUST nur das eigene Konto betreffen und der Begrenzung der Anfragen unterliegen.

##### Scenario: Eigene Daten herunterladen
- **GIVEN** ein Inhaber mit einer frischen Anmeldung
- **WHEN** er den Export anfordert
- **THEN** erhält er eine JSON-Datei mit seinen Daten, Passkey-Namen, den betreffenden Protokolleinträgen und dem Nachrichtenverlauf

##### Scenario: Export enthält keine Geheimnisse
- **GIVEN** ein Konto mit Passwort, zweitem Faktor, Wiederherstellungscodes und Passkeys
- **WHEN** der Inhaber den Export anfordert
- **THEN** enthält die Datei weder Hash, noch Schlüssel, Codes, Stempel oder fremde Kennungen

##### Scenario: Export ohne frische Anmeldung
- **GIVEN** ein Inhaber, dessen Anmeldung länger als 5 Minuten zurückliegt
- **WHEN** er den Export anfordert
- **THEN** wird die Anfrage abgelehnt

##### Scenario: Export ohne starke Anmeldung
- **GIVEN** ein Inhaber mit Passkey, der sich nur mit Passwort angemeldet hat
- **WHEN** er den Export anfordert
- **THEN** wird der Export abgelehnt

##### Scenario: Export ohne Anmeldung
- **GIVEN** keine Sitzung
- **WHEN** jemand den Export anfordert
- **THEN** wird die Anfrage abgelehnt

##### Scenario: Fremde Daten
- **GIVEN** zwei Konten
- **WHEN** das erste den Export anfordert
- **THEN** enthält er nichts vom zweiten

##### Scenario: Antwort wird nicht zwischengespeichert
- **WHEN** ein Export ausgeliefert wird
- **THEN** ist er als Datei gekennzeichnet und von der Zwischenspeicherung ausgenommen

##### Scenario: Zu viele Exporte
- **WHEN** der Export in kurzer Zeit sehr oft angefordert wird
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

#### Requirement: Passwort ändern
Das System SHALL angemeldeten Inhabern das Ändern des Passworts unter Angabe des aktuellen Passworts ermöglichen. Andere Sitzungen MUST innerhalb von 1 Minute enden, und der Inhaber MUST benachrichtigt werden. Fehlversuche MUST zur automatischen Sperre zählen.

##### Scenario: Passwort ändern
- **WHEN** der Inhaber das richtige aktuelle und ein gültiges neues Passwort eingibt
- **THEN** gilt nur noch das neue Passwort
- **AND** andere Sitzungen enden, die aktuelle bleibt

##### Scenario: Aktuelles Passwort falsch
- **WHEN** das aktuelle Passwort falsch ist
- **THEN** bleibt das Passwort unverändert

## Anwendungsrahmen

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
