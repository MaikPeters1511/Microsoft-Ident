# Capability: production-runtime

> Dauerhafte Spec. Sie enthält die abgenommenen Requirements; Änderungen kommen als neue Change-Spec nach `UserStories/`.
> Quellen: [production-runtime](../archive/2026-11-27-production-runtime.openspec.md) und [production-hardening](../archive/2026-11-27-production-hardening.openspec.md) (abgenommen am 2026-11-27), [delivery-reliability](../archive/2026-11-28-delivery-reliability.openspec.md), [backup-restore](../archive/2026-11-28-backup-restore.openspec.md) und [operations-logs](../archive/2026-11-28-operations-logs.openspec.md) (abgenommen am 2026-11-28).
> Beenden aller Sitzungen: [sign-out-everywhere](../archive/2026-12-07-sign-out-everywhere.openspec.md), abgenommen am 2026-12-07.
> Nachrichtenverlauf und Prüfbefehl für Löschungen: [account-deletion-export](../archive/2026-12-17-account-deletion-export.openspec.md), abgenommen am 2026-12-17.
> Das sind die Etappen 1 bis 4b der Produktionsreife. **Die Anwendung ist damit noch nicht produktionsreif** ([Checkliste](../../docs/security/production-checklist.md)). Entwurf: [ADR 0008](../../docs/adr/0008-zielbetrieb-mit-compose.md), [ADR 0009](../../docs/adr/0009-haertung-des-zielbetriebs.md), [ADR 0010](../../docs/adr/0010-dauerhafte-zustellung.md), [ADR 0011](../../docs/adr/0011-sicherung-und-wiederherstellung.md), [ADR 0012](../../docs/adr/0012-protokolle-und-handbuch.md). Anleitung: [Betriebshandbuch](../../docs/betrieb/handbuch.md).

## Voraussetzungen des Betriebs
- Interner DNS-Name (keine IP-Adresse), Zertifikat und Schlüssel dafür als Dateien; alle Geräte vertrauen der ausstellenden Stelle.
- Der Mailserver kann TLS. Für sein Zertifikat und jedes Zwischenzertifikat nennt die Zertifizierungsstelle eine Sperrliste **per HTTP**, die aus dem API-Container erreichbar ist.
- Ein Zertifikat samt Schlüssel nur zum Verschlüsseln der Data-Protection-Schlüssel (selbstsigniert genügt). Es wird getrennt gesichert; frühere Zertifikate bleiben dauerhaft erhalten.
- Ein Zertifikat samt Schlüssel für die Datenbank und das Zertifikat der ausstellenden Stelle.
- Der Betrieb ruft den Prüfbefehl der Zustellung selbst regelmäßig auf und richtet die Benachrichtigung ein. **Ohne das alarmiert niemand.** Scheitert schon der Aufruf, etwa weil die API ausgefallen ist, soll das als Alarm zählen.
- **Sicherung:** Zwei GnuPG-Schlüsselpaare ohne Ablaufdatum. Auf dem Server liegen der öffentliche Schlüssel zum Verschlüsseln und das Paar zum Signieren (privater Schlüssel ohne Passwort). Den privaten Schlüssel zum Entschlüsseln bewahrt der Betrieb **getrennt vom Server** auf, den öffentlichen Signierschlüssel zusätzlich außerhalb. Geht der Entschlüsselungsschlüssel verloren, sind alle Sicherungen unbrauchbar.
- Der Betrieb ruft Sicherung und Prüfbefehl mindestens täglich selbst auf, richtet die Benachrichtigung ein, bringt die Sicherungen auf ein anderes Gerät und probt die Wiederherstellung. **Ohne das entsteht keine Sicherung und niemand wird alarmiert.**
- Zertifikate, private Schlüssel, Geheimnisdateien und Einstellungen sind **nicht** in der Sicherung; der Betrieb sichert sie getrennt.
- Für eine vor Etappe 4a angelegte Datenbank legt der Betrieb das Nur-Lese-Konto einmalig an; ohne das scheitert der Schemaschritt.
- Die laufende API erhält keinen Zugriff auf die Schlüssel zum Signieren oder Entschlüsseln und auf den Zielordner, und keine zusätzlichen Datenbankrechte.
- **Protokolle:** Der Betrieb ruft das Sichern der Protokolle selbst auf (empfohlen stündlich) und ebenso den Prüfbefehl, richtet die Benachrichtigung ein, stellt einen nur für das ausführende Konto zugänglichen Ordner bereit und startet und aktualisiert mit dem dafür vorgesehenen Befehl. **Ohne das wird nichts gesichert, nichts nach Alter gelöscht und niemand alarmiert.**
- Kein Container erhält Zugriff auf die Steuerung von Docker oder auf den Ordner der Protokolle.

## Grenzen
- Der Schutz des Admin-Protokolls richtet sich gegen Zugriffe mit den Rechten der API. Wer den Server oder das Verwalterkonto der Datenbank beherrscht, kann es weiterhin ändern.
- Die Verbindung zwischen Eingang und API bleibt im Netz der Container unverschlüsselt.
- Eine Nachricht wird unmittelbar **nach** der zugehörigen Änderung gespeichert, nicht in derselben Transaktion. Bricht die API dazwischen ab oder scheitert das Speichern, fehlt die Nachricht. Die Änderung bleibt erfolgreich; ein gescheitertes Speichern nennt nur das Log, der Prüfbefehl meldet es nicht.
- Bricht die API nach der Annahme durch den Mailserver ab, bevor sie das vermerkt hat, kann eine Nachricht doppelt ankommen.
- Registrierungen und noch nicht verarbeitete Anforderungen wie „Passwort vergessen“ liegen nur im Arbeitsspeicher. Nach einem Neustart muss die Person sie wiederholen.
- Gespeicherte Nachrichten enthalten Empfängeradresse, Kontokennung, Art, Sprache, Zeitpunkte, bei Nachrichten zur Administratorrolle die Angaben zu den Anmeldeverfahren sowie technische Angaben zur Zustellung. Die Adressen sind personenbezogene Daten.
- Die Zustellung ist für **eine** Instanz der API ausgelegt.
- Außerhalb der API stehen im Fehlerprotokoll des Eingangs nur kritische Meldungen; eine solche kritische Meldung könnte weiterhin die ganze Adresse nennen. Ein Token, das jemand abweichend von den Links in eine Adresse der API oder in den Pfad selbst schreibt, wird protokolliert.
- Ein wiederhergestellter Stand ist so alt wie die Sicherung: Frühere Passwörter und entfernte Passkeys gelten wieder; Änderungen an der 2FA sind rückgängig, verbrauchte Wiederherstellungscodes wieder gültig; gesperrte Konten sind frei, entzogene Administratorrollen zurück, gelöschte Konten wieder da; neuere Konten und Einträge im Admin-Protokoll fehlen, ebenso Vermerke über seitdem benutzte Einmalcodes und Passkey-Anfragen.
- Gelöschte Konten bleiben bis zum Ende der Aufbewahrungsfrist in Sicherungen.
- Die Signatur schützt nicht vor jemandem, der den Server beherrscht. Wer in den Zielordner schreiben kann, kann Sicherungen löschen oder ältere, echte übrig lassen.
- Der Prüfbefehl belegt nicht, dass sich eine Sicherung entschlüsseln lässt. Die Dauer einer Wiederherstellung ist nicht zugesichert.
- Protokollzeilen können fehlen, ohne dass es erkannt wird: nach einem Absturz, nach einem Neuerstellen ohne den vorgesehenen Befehl, aus dem kurzen Moment beim Aktualisieren oder wenn Docker wegen der Größengrenze Zeilen verwirft. Zwischen zwei Läufen können Zeilen doppelt vorkommen.
- Die 14 Tage gelten nur, solange das Sichern erfolgreich läuft, und rechnen ab der Sicherung einer Datei.
- Die gesicherten Protokolle sind nicht gegen Veränderung geschützt. Wer das ausführende Konto, ein Verwalterkonto oder den Server beherrscht, kann sie lesen, ändern und löschen. Kopien verantwortet der Betrieb.
- Die Protokolle enthalten personenbezogene Daten: IP-Adressen, Browserkennungen und bei der Verwaltung die interne Konto-ID. Ob Daten und Frist rechtlich passen, beurteilt der Betrieb.
- Manche Fehlermeldungen der Datenbank nennen einen Wert in der Meldung selbst; von Hand ausgeführtes SQL steht bei einem Fehler mit seinen Werten im Protokoll. Die Prüfung auf Geheimnisse deckt nur die getesteten Abläufe ab.

## Requirements

#### Requirement: Betrieb in Containern
Das System SHALL sich als Zusammenstellung von Containern betreiben lassen: Eingang, API, Datenbank und ein einmaliger Schritt für das Schema. Von außen MUST nur der Eingang erreichbar sein. Er MUST die Oberfläche und die API unter derselben Adresse über HTTPS mit mindestens TLS 1.2 ausliefern und Anfragen ohne Verschlüsselung auf HTTPS umleiten. Zertifikate und Geheimnisse MUST NOT in Images oder im Repository liegen; Geheimnisse MUST als Dateien bereitgestellt werden. Konten, 2FA und Passkeys MUST einen Neustart und neu erstellte Container überstehen.

##### Scenario: Anwendung im Zielbetrieb starten
- **GIVEN** vollständige Einstellungen, Zertifikat und Mailserver
- **WHEN** der Betrieb die Anwendung startet
- **THEN** ist die Oberfläche über HTTPS erreichbar
- **AND** ein Konto lässt sich anlegen, bestätigen und anmelden

##### Scenario: Von außen ist nur der Eingang erreichbar
- **WHEN** die Anwendung im Zielbetrieb läuft
- **THEN** sind API, Datenbank und Gesundheitsprüfungen von außen nicht erreichbar

##### Scenario: Anfrage ohne Verschlüsselung
- **WHEN** jemand die Anwendung ohne HTTPS aufruft
- **THEN** wird auf HTTPS umgeleitet

##### Scenario: Daten überstehen neu erstellte Container
- **GIVEN** ein Konto mit aktiver 2FA im Zielbetrieb
- **WHEN** die Container entfernt und neu erstellt werden
- **THEN** kann sich der Inhaber mit demselben zweiten Faktor anmelden

#### Requirement: Datenbankschema als eigener Schritt
Das System SHALL Änderungen am Datenbankschema in einem eigenen Schritt anwenden, bevor die API Anfragen annimmt. Scheitert er, MUST die API NOT starten. Ein erneuter Lauf ohne Änderungen MUST ohne Wirkung gelingen. Die API MUST außerhalb der Entwicklung beim Start NOT selbst das Schema ändern.

##### Scenario: Schema vor dem ersten Start anlegen
- **GIVEN** eine leere Datenbank
- **WHEN** der Betrieb die Anwendung startet
- **THEN** wird zuerst das Schema angelegt und danach nimmt die API Anfragen an

##### Scenario: Aktualisierung des Schemas scheitert
- **GIVEN** der Schemaschritt kann die Datenbank nicht ändern
- **WHEN** der Betrieb die Anwendung startet
- **THEN** endet der Schritt mit einem Fehler
- **AND** die API wird nicht gestartet

#### Requirement: Prüfung der Einstellungen beim Start
Das System SHALL außerhalb der Entwicklung beim Start seine Einstellungen prüfen und bei fehlenden oder unzulässigen Werten nicht starten. Pflicht sind die öffentliche Adresse (HTTPS), die Passkey-Domain, die erlaubten Hostnamen, die Datenbankverbindung, der Mailserver, die Absenderadresse, die Ablage der Data-Protection-Schlüssel, das Zertifikat samt privatem Schlüssel zu ihrer Verschlüsselung und der vertrauenswürdige Eingang. Die Datenbankverbindung MUST Verschlüsselung mit Prüfung von Zertifikat und Namen verlangen. Die öffentliche Adresse MUST NOT eine IP-Adresse sein. Die Passkey-Domain MUST dem Hostnamen der öffentlichen Adresse oder einer übergeordneten Domain davon entsprechen. Die Meldung MUST die betroffene Einstellung nennen und MUST NOT Werte von Geheimnissen enthalten.

##### Scenario: Pflichteinstellung fehlt
- GIVEN eine Pflichteinstellung fehlt
- WHEN die API außerhalb der Entwicklung startet
- THEN startet sie nicht
- AND die Meldung nennt die Einstellung ohne Geheimnisse

##### Scenario: IP-Adresse als öffentliche Adresse
- GIVEN die öffentliche Adresse ist eine IP-Adresse
- WHEN die API außerhalb der Entwicklung startet
- THEN startet sie nicht

##### Scenario: Passkey-Domain passt nicht zur Adresse
- GIVEN die Passkey-Domain gehört nicht zum Hostnamen der öffentlichen Adresse
- WHEN die API außerhalb der Entwicklung startet
- THEN startet sie nicht

##### Scenario: Datenbankverbindung ohne Prüfung
- GIVEN die Datenbankverbindung verlangt keine Verschlüsselung mit Prüfung von Zertifikat und Namen
- WHEN die API außerhalb der Entwicklung startet
- THEN startet sie nicht
- AND die Meldung nennt die Einstellung ohne Zugangsdaten

#### Requirement: Besucheradresse hinter dem Eingang
Das System SHALL für Begrenzungen die Adresse der Besucher verwenden, die der Eingang weitergibt. Angaben zur Besucheradresse MUST nur vom konfigurierten Eingang übernommen werden. Von Besuchern selbst mitgeschickte Angaben MUST wirkungslos sein.

##### Scenario: Begrenzung gilt je Besucher
- **GIVEN** ein Besucher hat sein Anfragekontingent ausgeschöpft
- **WHEN** ein anderer Besucher über denselben Eingang anfragt
- **THEN** wird dessen Anfrage angenommen

##### Scenario: Selbst angegebene Besucheradresse
- **GIVEN** ein Besucher hat sein Anfragekontingent ausgeschöpft
- **WHEN** er eine andere Besucheradresse mitschickt
- **THEN** bleibt er begrenzt

#### Requirement: Gesundheitsprüfung im Betrieb
Das System SHALL im Betrieb intern prüfbar machen, ob die API läuft und ob sie ihre Datenbank erreicht. Die Prüfungen MUST NOT über den Eingang erreichbar sein und MUST NOT Einzelheiten über Fehler oder Einstellungen ausliefern.

##### Scenario: Datenbank ist nicht erreichbar
- **GIVEN** die laufende Anwendung im Zielbetrieb
- **WHEN** die Datenbank ausfällt
- **THEN** meldet die Prüfung die API als nicht bereit, aber noch lebendig
- **AND** die Antwort nennt keine Einzelheiten

#### Requirement: Versand über den eigenen Mailserver
Das System SHALL Nachrichten außerhalb der Entwicklung ausschließlich verschlüsselt versenden, wahlweise mit STARTTLS (Standard) oder durchgehendem TLS, und das Zertifikat des Mailservers prüfen, einschließlich eines Widerrufs über die Sperrliste. Ist ein Zertifikat widerrufen oder seine Sperrliste nicht abrufbar, MUST NOT versendet werden. Die Anmeldung am Mailserver ist optional; Benutzername und Passwort MUST gemeinsam angegeben werden. Zugangsdaten MUST NOT in Logs erscheinen.

##### Scenario: Versand mit Anmeldung am Mailserver
- **GIVEN** ein Mailserver, der Verschlüsselung und Anmeldung verlangt
- **WHEN** die Anwendung eine Nachricht versendet
- **THEN** kommt sie an

##### Scenario: Mailserver ohne Verschlüsselung
- **GIVEN** ein Mailserver ohne Verschlüsselung
- **WHEN** die Anwendung außerhalb der Entwicklung eine Nachricht versenden will
- **THEN** wird nichts unverschlüsselt übertragen
- **AND** der Fehler steht im Log

##### Scenario: Widerrufenes Zertifikat des Mailservers
- **GIVEN** das Zertifikat des Mailservers ist widerrufen
- **WHEN** die Anwendung eine Nachricht versenden will
- **THEN** wird nichts versendet
- **AND** der Fehler steht im Log

##### Scenario: Sperrliste ist nicht abrufbar
- **GIVEN** die Sperrliste zum Zertifikat des Mailservers ist nicht abrufbar
- **WHEN** die Anwendung eine Nachricht versenden will
- **THEN** wird nichts versendet
- **AND** der Fehler steht im Log

##### Scenario: Falsche Zugangsdaten zum Mailserver
- **GIVEN** falsche Zugangsdaten zum Mailserver
- **WHEN** die Anwendung eine Nachricht versenden will
- **THEN** wird sie nicht versendet
- **AND** das Log nennt den Fehler ohne Passwort

##### Scenario: Unvollständige Zugangsdaten zum Mailserver
- **GIVEN** nur ein Benutzername oder nur ein Passwort ist angegeben
- **WHEN** die API außerhalb der Entwicklung startet
- **THEN** startet sie nicht

#### Requirement: Verschlüsselte Data-Protection-Schlüssel
Das System SHALL außerhalb der Entwicklung seine Data-Protection-Schlüssel mit einem Zertifikat des Betriebs verschlüsselt ablegen. Zertifikat und privater Schlüssel MUST als Dateien bereitgestellt werden und MUST NOT im Volume der Data-Protection-Schlüssel, in Images oder im Repository liegen. Ein Wechsel des Zertifikats MUST möglich sein, ohne dass vorhandene Daten unlesbar werden: Frühere Zertifikate lassen sich zum Entschlüsseln zusätzlich angeben. Der Ablauf der Gültigkeit allein MUST NOT vorhandene Daten unlesbar machen. Passt kein angegebenes Zertifikat zu den vorhandenen Schlüsseln, MUST die API NOT starten, statt unbemerkt neue Schlüssel zu verwenden.

##### Scenario: Schlüssel liegen verschlüsselt vor
- **WHEN** die Anwendung im Zielbetrieb einen Data-Protection-Schlüssel anlegt
- **THEN** steht sein geheimer Teil nur verschlüsselt in der Ablage

##### Scenario: Zertifikat wechseln
- **GIVEN** ein Konto mit aktiver 2FA im Zielbetrieb
- **WHEN** der Betrieb ein neues Zertifikat einsetzt, das bisherige zusätzlich angibt und die Container neu erstellt
- **THEN** kann sich der Inhaber mit demselben zweiten Faktor anmelden

##### Scenario: Passendes Zertifikat fehlt
- **GIVEN** vorhandene Schlüssel und nur ein Zertifikat, das nicht zu ihnen passt
- **WHEN** die API startet
- **THEN** startet sie nicht
- **AND** die Meldung nennt die betroffene Einstellung ohne Geheimnisse

#### Requirement: Sicherheitsheader der Oberfläche
Der Eingang SHALL jede Antwort für den Namen der Anwendung über HTTPS, auch Fehlerantworten, mit diesen Schutzangaben ausliefern: HSTS (ein Jahr, ohne Subdomains und Preload), `X-Content-Type-Options: nosniff`, `Referrer-Policy: no-referrer` und eine Content-Security-Policy. Jeder dieser Header MUST je Antwort genau einmal vorkommen. Die Richtlinie für die Oberfläche MUST Skripte nur aus eigenen Dateien zulassen (keine Inline-Skripte, kein `eval`), Stile nur aus eigenen Dateien oder mit einem je Antwort neu und zufällig erzeugten Kennwert (Nonce), Verbindungen nur zur eigenen Adresse, Bilder nur von der eigenen Adresse oder eingebettet als `data:`, und MUST das Einbetten in Seiten, Plug-ins, eine fremde Basisadresse und fremde Formularziele verbieten. `unsafe-inline` und `unsafe-eval` MUST NOT vorkommen. Die Oberfläche MUST unter dieser Richtlinie ohne Verstöße und mit unverändertem Aussehen funktionieren. Antworten der API behalten ihre strengere Richtlinie.

##### Scenario: Antworten tragen die Schutzangaben
- **WHEN** jemand eine Seite, eine Datei, die API oder eine nicht vorhandene Datei über HTTPS abruft
- **THEN** trägt jede Antwort jede Schutzangabe genau einmal

##### Scenario: Oberfläche funktioniert unter der Richtlinie
- **GIVEN** der ausgelieferte Build im Zielbetrieb
- **WHEN** eine Person im Browser die Seiten in beiden Sprachen und allen Themes bedient, einschließlich Einrichtung von 2FA mit QR-Code, Passkey-Anmeldung und Verwaltung
- **THEN** meldet der Browser keinen Verstoß gegen die Richtlinie
- **AND** die Oberfläche ist gestaltet wie in der Entwicklung

##### Scenario: Eingeschleustes Skript
- **GIVEN** eine geöffnete Seite im Zielbetrieb
- **WHEN** ein Inline-Skript in die Seite eingefügt wird
- **THEN** führt der Browser es nicht aus

##### Scenario: Einbetten in eine fremde Seite
- **WHEN** eine fremde Seite die Anwendung in einem Rahmen anzeigen will
- **THEN** zeigt der Browser sie nicht an

#### Requirement: Eingeschränkte Datenbankkonten
Das System SHALL für den Zielbetrieb getrennte Datenbankkonten verwenden. Die API MUST ein Konto ohne Verwalterrechte benutzen, das weder das Schema ändern noch Konten oder Rechte der Datenbank verwalten kann und beim Admin-Protokoll nur anfügen und lesen darf. Der Schemaschritt MUST ein davon getrenntes Konto benutzen, dem das Schema gehört. Das Verwalterkonto der Datenbank MUST NOT an API oder Schemaschritt weitergegeben werden. Die Rechte MUST nach jedem Schemaschritt auch für neu angelegte Tabellen stimmen; ein erneuter Lauf MUST ohne Wirkung gelingen. Für neue Tabellen MUST NOT stillschweigend mehr Rechte gelten als Lesen, Anfügen, Ändern und Löschen.

##### Scenario: API kann das Schema nicht ändern
- **WHEN** mit den Zugangsdaten der API eine Tabelle angelegt, geändert oder gelöscht oder ein Datenbankkonto angelegt werden soll
- **THEN** lehnt die Datenbank das ab

##### Scenario: Admin-Protokoll lässt sich nur ergänzen
- **GIVEN** ein Eintrag im Admin-Protokoll
- **WHEN** er mit den Zugangsdaten der API geändert oder gelöscht oder das Protokoll geleert werden soll
- **THEN** lehnt die Datenbank das ab
- **AND** die Anwendung kann weiterhin Einträge anfügen

##### Scenario: Anwendung arbeitet mit eingeschränkten Rechten
- **GIVEN** der Zielbetrieb mit den getrennten Konten
- **WHEN** Personen sich registrieren, anmelden, ihre Faktoren verwalten und die Verwaltung benutzen
- **THEN** gelingen die Abläufe

#### Requirement: Verschlüsselte Datenbankverbindung
Das System SHALL außerhalb der Entwicklung die Datenbank nur verschlüsselt ansprechen und dabei das Zertifikat samt Namen gegen eine vom Betrieb angegebene Zertifizierungsstelle prüfen. Das gilt für API und Schemaschritt. Die Datenbank im Zielbetrieb MUST unverschlüsselte Verbindungen über das Netz ablehnen. Eine Verbindungseinstellung ohne diese Prüfung MUST den Start verhindern. Die Prüfung MUST NOT abschaltbar sein.

##### Scenario: Verbindung ist verschlüsselt
- **WHEN** die Anwendung im Zielbetrieb läuft
- **THEN** sind ihre Verbindungen zur Datenbank verschlüsselt

##### Scenario: Unverschlüsselte Verbindung
- **WHEN** jemand die Datenbank über das Netz ohne Verschlüsselung anspricht
- **THEN** lehnt sie die Verbindung ab

##### Scenario: Fremdes Zertifikat der Datenbank
- **GIVEN** das Zertifikat der Datenbank stammt nicht von der angegebenen Zertifizierungsstelle
- **WHEN** der Betrieb die Anwendung startet
- **THEN** scheitert der Schemaschritt
- **AND** die API wird nicht gestartet

#### Requirement: Eingeschränkte Container
Die Container der Zusammenstellung SHALL nur die Rechte haben, die sie brauchen: Ihre Dienste MUST NOT als Root laufen, zusätzliche Rechte MUST NOT erlangt werden können, nicht benötigte Rechte des Betriebssystems (Linux Capabilities) MUST entzogen sein, und das Dateisystem MUST bis auf ausdrücklich benannte Orte für Daten und flüchtige Dateien nur lesbar sein. Für jeden Container MUST eine Grenze für Arbeitsspeicher und Prozesse gelten; der Betrieb kann sie anpassen. Ist für einen Dienst eine Ausnahme unvermeidbar, MUST sie mit Begründung dokumentiert sein.

##### Scenario: Container laufen eingeschränkt
- **WHEN** die Anwendung im Zielbetrieb läuft
- **THEN** läuft kein Dienst als Root, hat nur die dokumentierten Rechte und kann sein Programm nicht verändern
- **AND** für jeden Container gelten Grenzen für Arbeitsspeicher und Prozesse

#### Requirement: Dauerhafte Zustellung
Das System SHALL jede zum Versand angenommene Nachricht dauerhaft speichern, sodass sie Neustarts der API und neu erstellte Container übersteht. Es MUST die Zustellung mit wachsenden Abständen bis zu 24 Stunden nach der Annahme wiederholen. Als sofort endgültig MUST NOT mehr gelten als die Ablehnung der Nachricht oder ihres Empfängers durch den Mailserver; Fehler bei Verbindung, Verschlüsselung, Zertifikat oder Anmeldung MUST wiederholt werden. Die Regeln zur Verschlüsselung und Zertifikatsprüfung gelten für jeden Versuch. Eine zugestellte Nachricht MUST NOT erneut zugestellt und MUST spätestens 1 Stunde nach der Zustellung nicht mehr gespeichert sein.

##### Scenario: Neustart bei offener Nachricht
- **GIVEN** eine noch nicht zugestellte Nachricht, weil der Mailserver nicht erreichbar ist
- **WHEN** die API neu erstellt wird und der Mailserver danach wieder erreichbar ist
- **THEN** wird die Nachricht zugestellt

##### Scenario: Mailserver nimmt vorübergehend nicht an
- **GIVEN** der Mailserver ist nicht erreichbar oder weist die Anmeldung ab
- **WHEN** die Störung innerhalb von 24 Stunden behoben wird
- **THEN** wird die Nachricht ohne Zutun zugestellt

##### Scenario: Mailserver lehnt die Nachricht endgültig ab
- **WHEN** der Mailserver den Empfänger endgültig ablehnt
- **THEN** wird die Zustellung nicht wiederholt
- **AND** die Nachricht gilt als gescheitert

##### Scenario: Zustellung wird nach der Frist aufgegeben
- **GIVEN** eine Nachricht, die seit mehr als 24 Stunden nicht zugestellt werden konnte
- **WHEN** der nächste Versuch scheitert
- **THEN** gilt sie als gescheitert

##### Scenario: Zugestellte Nachricht bleibt nicht gespeichert
- **WHEN** eine Nachricht zugestellt wurde
- **THEN** ist sie spätestens nach 1 Stunde nicht mehr gespeichert

#### Requirement: Keine Geheimnisse in gespeicherten Nachrichten
Gespeicherte Daten zur Zustellung, auch zu gescheiterten Nachrichten und in deren Fehlerangaben, MUST NOT Passwörter, Codes, Tokens oder Links mit Tokens enthalten. Ein Link zum Bestätigen oder Zurücksetzen MUST erst beim Versand erzeugt werden; seine Gültigkeit beginnt dann. Beim Versand MUST dieselbe Voraussetzung gelten wie beim Anfordern. Ist sie entfallen, MUST nichts versendet werden, ohne dass die Nachricht als gescheitert gilt. Eine Registrierung und ihr Passwort MUST NOT dauerhaft gespeichert werden.

##### Scenario: Gespeicherte Nachricht enthält kein Token
- **GIVEN** nicht zustellbare Nachrichten zum Bestätigen und zum Zurücksetzen
- **WHEN** man die gespeicherten Daten liest
- **THEN** enthalten sie weder Link noch Token noch Passwort

##### Scenario: Verzögerter Link funktioniert
- **GIVEN** eine Nachricht zum Zurücksetzen konnte erst später zugestellt werden
- **WHEN** der Inhaber den Link darin verwendet
- **THEN** kann er sein Passwort neu setzen

##### Scenario: Anlass ist inzwischen entfallen
- **GIVEN** eine offene Bestätigungsnachricht
- **WHEN** das Konto vor ihrer Zustellung bestätigt wird
- **THEN** wird sie nicht versendet
- **AND** sie gilt nicht als gescheitert

##### Scenario: Registrierung wird nicht gespeichert
- **GIVEN** eine Registrierung, die nicht verarbeitet werden kann
- **WHEN** man die gespeicherten Daten liest
- **THEN** enthalten sie das Passwort nicht

#### Requirement: Dauerhafte Zustellung verrät keine Konten
Das Speichern von Nachrichten MUST NOT dazu führen, dass sich anhand der Antwort oder ihrer Dauer unterscheiden lässt, ob zu einer Adresse ein Konto existiert. Das gilt besonders für Anmeldeversuche, die bei einem vorhandenen Konto die automatische Sperre auslösen.

##### Scenario: Sperrende Anmeldung verrät das Konto nicht
- **GIVEN** je eine Adresse mit und ohne Konto, jeweils einen Fehlversuch vor der Grenze
- **WHEN** der nächste Anmeldeversuch scheitert und das Speichern der Nachricht langsam ist
- **THEN** unterscheiden sich Antwort und Dauer nicht erkennbar

#### Requirement: Prüfbefehl für den Betrieb
Das System SHALL im Container der API einen Befehl bereitstellen, den der Betrieb ohne Zugang von außen aufruft. Er MUST mit Exitcode 0 enden, wenn nichts vorliegt, mit 1, wenn Nachrichten gescheitert sind, eine Nachricht seit mehr als 15 Minuten offen ist oder eine Registrierung gescheitert ist, und mit 2, wenn er selbst nicht prüfen kann. Die Ausgabe MUST Anzahl, Art und Alter nennen und MUST NOT Adressen, Kontokennungen, Inhalte oder Geheimnisse enthalten. Von einer gescheiterten Registrierung MUST nur Zeitpunkt und Art des Fehlers festgehalten werden. Kann nicht einmal das gespeichert werden, steht der Fehler im Log.

##### Scenario: Nichts zu melden
- **WHEN** keine Nachricht und keine Registrierung gescheitert ist und keine festhängt
- **THEN** endet der Prüfbefehl mit Exitcode 0

##### Scenario: Gescheiterte Zustellung wird gemeldet
- **GIVEN** eine gescheiterte Nachricht
- **WHEN** der Betrieb den Prüfbefehl aufruft
- **THEN** endet er mit Exitcode 1 und nennt Anzahl und Art
- **AND** die Ausgabe enthält keine Adresse

##### Scenario: Festhängende Nachricht wird gemeldet
- **GIVEN** eine Nachricht ist seit mehr als 15 Minuten offen
- **WHEN** der Betrieb den Prüfbefehl aufruft
- **THEN** endet er mit Exitcode 1

##### Scenario: Gescheiterte Registrierung wird gemeldet
- **GIVEN** eine angenommene Registrierung konnte nicht verarbeitet werden
- **WHEN** wieder gespeichert werden kann und der Betrieb den Prüfbefehl aufruft
- **THEN** endet er mit Exitcode 1
- **AND** die Ausgabe enthält weder Adresse noch Passwort

##### Scenario: Prüfung ist nicht möglich
- **GIVEN** die Datenbank ist nicht erreichbar
- **WHEN** der Betrieb den Prüfbefehl aufruft
- **THEN** endet er mit Exitcode 2 ohne Geheimnisse in der Ausgabe

#### Requirement: Gescheitertes behandeln
Das System SHALL dem Betrieb Befehle im Container bereitstellen, um alle gescheiterten Nachrichten erneut zur Zustellung einzustellen oder Gescheitertes zu verwerfen. Erneut eingestellte Nachrichten bekommen wieder 24 Stunden. Gescheiterte Registrierungen lassen sich nur verwerfen. Ohne Zutun MUST Gescheitertes spätestens nach 7 Tagen gelöscht werden.

##### Scenario: Nach behobener Störung erneut zustellen
- **GIVEN** eine gescheiterte Nachricht und die Ursache ist behoben
- **WHEN** der Betrieb sie erneut einstellt
- **THEN** wird sie zugestellt
- **AND** der Prüfbefehl meldet nichts mehr

##### Scenario: Gescheitertes verwerfen
- **WHEN** der Betrieb Gescheitertes verwirft
- **THEN** ist es nicht mehr gespeichert
- **AND** der Prüfbefehl meldet nichts mehr

##### Scenario: Gescheitertes läuft ab
- **GIVEN** Gescheitertes ist älter als 7 Tage
- **WHEN** die Anwendung läuft
- **THEN** wird es gelöscht

#### Requirement: Speicher der Zustellung mit eingeschränkten Rechten
Im Zielbetrieb MUST der Schemaschritt alles anlegen und ändern, was die Zustellung in der Datenbank braucht. Die API MUST damit allein mit ihrem eingeschränkten Konto arbeiten und MUST NOT dafür das Schema ändern dürfen. Ihre Rechte am Admin-Protokoll bleiben unverändert.

##### Scenario: Zustellung mit eingeschränkten Rechten
- **GIVEN** der Zielbetrieb mit den getrennten Datenbankkonten
- **WHEN** Nachrichten gespeichert, wiederholt, zugestellt und gelöscht werden
- **THEN** gelingt das mit dem Konto der API
- **AND** dieses Konto kann die Tabellen der Zustellung weder ändern noch löschen

#### Requirement: Geschützte Sicherung
Das System SHALL dem Betrieb einen Befehl bereitstellen, der im laufenden Betrieb die Datenbank und die Schlüssel der Anwendung als **eine** zusammengehörige Sicherung in einen vom Betrieb gewählten Ordner schreibt. Die Anwendung MUST dabei nutzbar bleiben, und alle Schlüssel, die für die gesicherten Daten nötig sind, MUST enthalten sein. Die Datenbank MUST dabei mit einem eigenen Konto gelesen werden, das weder Daten noch Schema ändern kann; die API MUST NOT dessen Zugangsdaten erhalten. Die Sicherung MUST verschlüsselt und signiert sein und ihren Zeitpunkt geschützt gegen Veränderung enthalten. Der Server MUST NOT den privaten Schlüssel zum Entschlüsseln benötigen. Unverschlüsselte Inhalte MUST NOT in den Zielordner oder in dauerhaften Speicher gelangen. Eine unvollständige Sicherung MUST NOT als Sicherung gelten. Scheitert der Lauf, MUST der Befehl mit einem Fehler enden und vorhandene Sicherungen unverändert lassen. Ausgaben MUST NOT Geheimnisse oder Inhalte der Daten enthalten.

##### Scenario: Sicherung im laufenden Betrieb
- **GIVEN** die laufende Anwendung im Zielbetrieb
- **WHEN** der Betrieb eine Sicherung erstellt
- **THEN** liegt eine neue vollständige Sicherung im gewählten Ordner
- **AND** die Anwendung bleibt währenddessen nutzbar

##### Scenario: Das Konto der Sicherung kann nur lesen
- **WHEN** mit den Zugangsdaten der Sicherung Daten angelegt, geändert oder gelöscht oder das Schema geändert werden soll
- **THEN** lehnt die Datenbank das ab

##### Scenario: Sicherung verrät ihren Inhalt nicht
- **GIVEN** eine Sicherung mit Konten
- **WHEN** jemand ohne den privaten Schlüssel die Dateien im Zielordner liest
- **THEN** findet er weder Adressen noch Passwort-Hashes noch Schlüssel der Anwendung

##### Scenario: Sicherung scheitert
- **GIVEN** eine frühere Sicherung im Zielordner und die Datenbank ist nicht erreichbar
- **WHEN** der Betrieb eine Sicherung erstellt
- **THEN** endet der Befehl mit einem Fehler ohne Geheimnisse in der Ausgabe
- **AND** es gibt keine neue Sicherung und die frühere bleibt unverändert

##### Scenario: Schlüsselangaben für die Sicherung fehlen
- **GIVEN** der öffentliche Schlüssel zum Verschlüsseln oder der private Schlüssel zum Signieren fehlt oder ist unbrauchbar
- **WHEN** der Betrieb eine Sicherung erstellt
- **THEN** wird nichts in den Zielordner geschrieben
- **AND** die Meldung nennt die betroffene Angabe

#### Requirement: Herkunft und Unversehrtheit
Die Wiederherstellung SHALL vor jeder Änderung am Ziel prüfen, dass die Sicherung mit einem Schlüssel signiert ist, dessen öffentlichen Teil der Betrieb dafür angibt, dass sie vollständig und unverändert ist und dass sie sich entschlüsseln lässt. Ein mit der Sicherung mitgelieferter Schlüssel MUST NOT als Vertrauensgrundlage dienen. Besteht eine Prüfung nicht, MUST das Ziel unverändert bleiben. Die Prüfung MUST NOT abschaltbar sein. Der Betrieb MUST vor dem Wiederherstellen den Zeitpunkt der Sicherung sehen.

##### Scenario: Fremde Sicherung wird abgelehnt
- **GIVEN** eine gültig verschlüsselte Sicherung, die mit einem anderen Schlüssel oder gar nicht signiert ist
- **WHEN** der Betrieb sie wiederherstellen will
- **THEN** wird sie abgelehnt
- **AND** das Ziel bleibt unverändert

##### Scenario: Veränderte Sicherung wird abgelehnt
- **GIVEN** eine Sicherung, die verändert oder abgeschnitten wurde
- **WHEN** der Betrieb sie wiederherstellen will
- **THEN** wird sie abgelehnt
- **AND** das Ziel bleibt unverändert

##### Scenario: Falscher privater Schlüssel
- **GIVEN** ein privater Schlüssel, der nicht zur Sicherung passt
- **WHEN** der Betrieb sie wiederherstellen will
- **THEN** endet die Wiederherstellung mit einem Fehler ohne Geheimnisse in der Ausgabe
- **AND** das Ziel bleibt unverändert

#### Requirement: Wiederherstellung in eine leere Umgebung
Das System SHALL eine Sicherung in eine leere Zielumgebung wiederherstellen, mit den Zertifikaten und Geheimnissen, die der Betrieb getrennt gesichert hat. Danach MUST der Stand von Konten, Rollen, Sperren, 2FA, Passkeys und Admin-Protokoll dem gesicherten entsprechen, abgesehen von den Änderungen aus der Requirement „Keine alten Anmeldungen nach der Wiederherstellung“; Passkeys bleiben bei unverändertem Namen der Anwendung nutzbar. Die Rechte der Datenbankkonten MUST wie nach dem Schemaschritt gelten. Ein Ziel, das schon Daten oder Schlüssel der Anwendung enthält, MUST abgelehnt und nicht verändert werden. Bricht die Wiederherstellung ab, MUST die Anwendung NOT mit dem unvollständigen Stand starten.

##### Scenario: Anmeldung nach der Wiederherstellung
- **GIVEN** eine Sicherung mit einem Konto mit aktiver 2FA und eine leere Umgebung
- **WHEN** der Betrieb die Sicherung wiederherstellt und die Anwendung startet
- **THEN** kann sich der Inhaber mit demselben Passwort und demselben zweiten Faktor anmelden

##### Scenario: Passkey nach der Wiederherstellung
- **GIVEN** eine Sicherung mit einem Konto mit Passkey
- **WHEN** sie unter demselben Namen der Anwendung wiederhergestellt wurde
- **THEN** kann sich der Inhaber mit diesem Passkey anmelden

##### Scenario: Eingeschränkte Rechte nach der Wiederherstellung
- **WHEN** eine Sicherung wiederhergestellt wurde
- **THEN** kann die Anwendung arbeiten
- **AND** ihr Datenbankkonto kann weder das Schema noch vorhandene Einträge im Admin-Protokoll ändern

##### Scenario: Ziel enthält schon Daten
- **GIVEN** ein Ziel mit Daten oder Schlüsseln der Anwendung
- **WHEN** der Betrieb eine Sicherung wiederherstellen will
- **THEN** wird die Wiederherstellung abgelehnt
- **AND** die vorhandenen Daten bleiben unverändert

##### Scenario: Wiederherstellung bricht ab
- **GIVEN** eine Wiederherstellung, die nach Beginn der Änderungen scheitert
- **WHEN** der Betrieb die Anwendung starten will
- **THEN** nimmt sie keine Anfragen an

#### Requirement: Keine alten Anmeldungen nach der Wiederherstellung
Bevor die wiederhergestellte Anwendung Anfragen annimmt, MUST alle vor der Wiederherstellung begonnenen Sitzungen und gemerkten Geräte sowie früher versendete Links zum Bestätigen und Zurücksetzen ungültig sein. Gespeicherte offene und gescheiterte Nachrichten sowie Vermerke über gescheiterte Registrierungen MUST verworfen sein. Dieser Schritt MUST Teil der Wiederherstellung und nicht abschaltbar sein. Scheitert er, MUST die Anwendung NOT starten. Passwörter, zweite Faktoren und Passkeys bleiben dabei unverändert.

##### Scenario: Alte Sitzung nach der Wiederherstellung
- **GIVEN** eine Person, die beim Erstellen der Sicherung angemeldet war
- **WHEN** die Sicherung wiederhergestellt wurde und sie ihre bisherige Sitzung verwendet
- **THEN** ist sie nicht angemeldet

##### Scenario: Alter Link nach der Wiederherstellung
- **GIVEN** ein vor der Sicherung versendeter Link zum Zurücksetzen
- **WHEN** jemand ihn nach der Wiederherstellung verwendet
- **THEN** wird er abgelehnt

##### Scenario: Gesicherte Nachrichten werden nicht versendet
- **GIVEN** eine Sicherung mit einer offenen und einer gescheiterten Nachricht
- **WHEN** sie wiederhergestellt wurde und die Anwendung läuft
- **THEN** wird keine der beiden versendet
- **AND** der Prüfbefehl der Zustellung meldet nichts

#### Requirement: Aufbewahrung der Sicherungen
Nach einer erfolgreichen Sicherung SHALL das System Sicherungen löschen, die älter als die Aufbewahrungsfrist sind (Standard 14 Tage, mindestens 1 Tag). Die neueste Sicherung MUST NOT gelöscht werden. Nach einem gescheiterten Lauf MUST nichts gelöscht werden. Dateien, die nicht als Sicherung dieser Anwendung erkennbar sind, MUST unberührt bleiben. Eine unzulässige Frist MUST zu einem Fehler führen, ohne etwas zu löschen.

##### Scenario: Abgelaufene Sicherungen werden gelöscht
- **GIVEN** Sicherungen innerhalb und außerhalb der Aufbewahrungsfrist
- **WHEN** eine neue Sicherung erfolgreich erstellt wurde
- **THEN** sind nur die abgelaufenen gelöscht

##### Scenario: Kein Aufräumen nach einem Fehlschlag
- **GIVEN** abgelaufene Sicherungen
- **WHEN** eine neue Sicherung scheitert
- **THEN** bleiben alle vorhandenen Sicherungen erhalten

##### Scenario: Andere Dateien bleiben erhalten
- **GIVEN** andere alte Dateien im Zielordner
- **WHEN** abgelaufene Sicherungen gelöscht werden
- **THEN** bleiben die anderen Dateien unverändert

##### Scenario: Unzulässige Aufbewahrungsfrist
- **GIVEN** eine Aufbewahrungsfrist unter einem Tag oder keine Zahl
- **WHEN** der Betrieb eine Sicherung erstellt
- **THEN** endet der Befehl mit einem Fehler
- **AND** es wird nichts gelöscht

#### Requirement: Prüfbefehl für die Sicherung
Das System SHALL einen Befehl bereitstellen, der die neueste Sicherung im Zielordner prüft. Er MUST mit Exitcode 0 enden, wenn sie gültig signiert, unversehrt und höchstens 26 Stunden alt ist, mit 1, wenn es keine Sicherung gibt oder die neueste zu alt, beschädigt oder nicht gültig signiert ist, und mit 2, wenn er selbst nicht prüfen kann. Das Alter MUST sich nach dem in der Signatur geschützten Zeitpunkt richten, nicht nach Angaben des Dateisystems. Liegt der Zeitpunkt in der Zukunft über eine kleine Abweichung der Uhren hinaus, MUST das als Fehler gelten. Die Ausgabe MUST Zeitpunkt oder Alter nennen und MUST NOT Inhalte oder Geheimnisse enthalten.

##### Scenario: Aktuelle Sicherung vorhanden
- **GIVEN** die neueste Sicherung ist unversehrt und höchstens 26 Stunden alt
- **WHEN** der Betrieb die Sicherung prüft
- **THEN** endet der Befehl mit Exitcode 0

##### Scenario: Sicherung ist zu alt
- **GIVEN** die neueste Sicherung ist älter als 26 Stunden, auch wenn ihre Datei neu kopiert wurde
- **WHEN** der Betrieb die Sicherung prüft
- **THEN** endet der Befehl mit Exitcode 1

##### Scenario: Noch keine Sicherung
- **GIVEN** der Zielordner enthält keine Sicherung
- **WHEN** der Betrieb die Sicherung prüft
- **THEN** endet der Befehl mit Exitcode 1

##### Scenario: Neueste Sicherung ist nicht vertrauenswürdig
- **GIVEN** die neueste Sicherung ist beschädigt, fremd signiert oder trägt einen Zeitpunkt in der Zukunft
- **WHEN** der Betrieb die Sicherung prüft
- **THEN** endet der Befehl mit Exitcode 1

##### Scenario: Zielordner ist nicht erreichbar
- **GIVEN** der Zielordner fehlt oder ist nicht lesbar
- **WHEN** der Betrieb die Sicherung prüft
- **THEN** endet der Befehl mit Exitcode 2

#### Requirement: Keine Tokens in den Protokollen des Eingangs
Die Links zum Bestätigen und Zurücksetzen tragen ihr Token in der Adresse. Die Protokolle der Container MUST NOT diese Tokens festhalten. Der Eingang MUST im Zugriffsprotokoll von der angefragten Adresse nur den Pfad ohne Anfrageparameter und MUST NOT einen Referer festhalten; Besucheradresse, Zeitpunkt, Methode und Status bleiben. Sein Fehlerprotokoll, dessen Format sich nicht ändern lässt, MUST außerhalb der API auf kritische Meldungen beschränkt sein. Fehlermeldungen des Eingangs zur API MUST erhalten bleiben.

##### Scenario: Link aus einer E-Mail steht nicht im Protokoll
- **WHEN** jemand einen Link zum Bestätigen oder Zurücksetzen aufruft, mit oder ohne Verschlüsselung, auch für einen fremden Hostnamen oder als Referer
- **THEN** enthält kein Protokoll der Container das Token
- **AND** das Zugriffsprotokoll nennt Pfad und Status

##### Scenario: Fehlerhafte Anfrage mit Token
- **WHEN** der Eingang eine Anfrage an die Seite eines Links ablehnt
- **THEN** enthält kein Protokoll der Container das Token

##### Scenario: Nicht erreichbare API bleibt sichtbar
- **GIVEN** die API ist nicht erreichbar
- **WHEN** eine Anfrage an die API eingeht
- **THEN** nennt das Fehlerprotokoll des Eingangs den Fehler

#### Requirement: Protokolle sichern
Das System SHALL dem Betrieb einen Befehl bereitstellen, der die Protokollzeilen von Eingang, API, Datenbank und Schemaschritt seit dem letzten erfolgreichen Lauf in einen vom Betrieb gewählten Ordner schreibt, je Zeile mit Zeitpunkt und Dienst erkennbar. Solange die Container und Docker die Zeilen vorhalten, MUST zwischen zwei erfolgreichen Läufen keine Zeile fehlen. Neu angelegte Dateien MUST nur für das ausführende Konto lesbar und schreibbar sein, auch während sie entstehen. Eine unvollständige Sicherung MUST NOT als gesichert gelten; nach einem Fehlschlag MUST der nächste erfolgreiche Lauf die Zeilen nachholen. Der Ordner MUST NOT stillschweigend angelegt werden. Gleichzeitige Läufe MUST NOT zu fehlenden oder vermischten Zeilen führen. Die Ausgabe des Befehls MUST NOT Inhalte der Protokolle enthalten.

##### Scenario: Neue Zeilen werden gesichert
- **GIVEN** die laufende Anwendung im Zielbetrieb und eine frühere Sicherung der Protokolle
- **WHEN** danach Anfragen eingehen und der Betrieb die Protokolle erneut sichert
- **THEN** enthalten die Sicherungen zusammen alle Zeilen der Dienste
- **AND** die Ausgabe des Befehls nennt keine Inhalte

##### Scenario: Gesicherte Protokolle sind nur für das ausführende Konto lesbar
- **WHEN** der Betrieb die Protokolle sichert
- **THEN** haben weder die Gruppe noch andere Konten Rechte an den neuen Dateien

##### Scenario: Sichern der Protokolle scheitert
- **GIVEN** das Sichern ist nicht möglich, etwa weil Docker nicht antwortet oder nicht geschrieben werden kann
- **WHEN** der Betrieb die Protokolle sichert
- **THEN** endet der Befehl mit einem Fehler
- **AND** der Lauf gilt nicht als erfolgreich, und der nächste erfolgreiche Lauf enthält die fehlenden Zeilen

##### Scenario: Ordner für die Protokolle fehlt
- **GIVEN** der gewählte Ordner fehlt oder ist nicht angegeben
- **WHEN** der Betrieb die Protokolle sichert
- **THEN** endet der Befehl mit einem Fehler, der die Einstellung nennt
- **AND** es wird kein Ordner angelegt

##### Scenario: Zwei Läufe zur gleichen Zeit
- **WHEN** das Sichern gestartet wird, während ein Lauf noch läuft
- **THEN** fehlt keine Zeile und keine Datei vermischt zwei Läufe

#### Requirement: Alte Protokolle löschen
Nach einem erfolgreichen Lauf SHALL das System gesicherte Protokolle löschen, die älter als die Aufbewahrungsfrist sind (Standard 14 Tage, mindestens 1 Tag). Die Dateien des aktuellen Laufs MUST erhalten bleiben. Nach einem gescheiterten Lauf MUST nichts gelöscht werden. Dateien, die nicht als gesicherte Protokolle dieser Anwendung erkennbar sind, MUST unberührt bleiben. Eine unzulässige Frist MUST zu einem Fehler führen, ohne etwas zu schreiben oder zu löschen.

##### Scenario: Abgelaufene Protokolle werden gelöscht
- **GIVEN** gesicherte Protokolle innerhalb und außerhalb der Frist
- **WHEN** die Protokolle erfolgreich gesichert wurden
- **THEN** sind nur die abgelaufenen gelöscht

##### Scenario: Nach gescheitertem Sichern bleiben alte Protokolle
- **GIVEN** abgelaufene gesicherte Protokolle
- **WHEN** das Sichern scheitert
- **THEN** bleiben alle vorhandenen Dateien erhalten

##### Scenario: Fremde Dateien im Protokollordner
- **GIVEN** andere alte Dateien im Ordner
- **WHEN** abgelaufene Protokolle gelöscht werden
- **THEN** bleiben die anderen Dateien unverändert

##### Scenario: Unzulässige Frist für Protokolle
- **GIVEN** eine Frist unter einem Tag oder keine ganze Zahl
- **WHEN** der Betrieb die Protokolle sichert
- **THEN** endet der Befehl mit einem Fehler
- **AND** es wird nichts geschrieben oder gelöscht

#### Requirement: Prüfbefehl für die Protokollsicherung
Das System SHALL einen Befehl bereitstellen, der prüft, ob die Protokolle aktuell gesichert sind. Er MUST mit Exitcode 0 enden, wenn der letzte erfolgreiche Lauf höchstens 2 Stunden zurückliegt, mit 1, wenn er länger zurückliegt oder es keinen gibt, und mit 2, wenn er selbst nicht prüfen kann. Maßgeblich MUST der beim Lauf festgehaltene Zeitpunkt sein, nicht die Angabe des Dateisystems. Ein Zeitpunkt in der Zukunft über eine kleine Abweichung der Uhren hinaus MUST als Fehler gelten. Die Ausgabe MUST NOT Inhalte der Protokolle enthalten.

##### Scenario: Protokolle sind aktuell gesichert
- **GIVEN** der letzte erfolgreiche Lauf liegt höchstens 2 Stunden zurück
- **WHEN** der Betrieb die Protokollsicherung prüft
- **THEN** endet der Befehl mit Exitcode 0

##### Scenario: Protokollsicherung ist überfällig
- **GIVEN** der letzte erfolgreiche Lauf liegt länger als 2 Stunden zurück oder es gibt keinen
- **WHEN** der Betrieb die Protokollsicherung prüft
- **THEN** endet der Befehl mit Exitcode 1

##### Scenario: Protokollsicherung lässt sich nicht prüfen
- **GIVEN** der Ordner fehlt oder ist nicht lesbar
- **WHEN** der Betrieb die Protokollsicherung prüft
- **THEN** endet der Befehl mit Exitcode 2

#### Requirement: Aktualisieren ohne Verlust der Protokolle
Das System SHALL dem Betrieb einen Befehl zum Starten und Aktualisieren bereitstellen, der zuerst die Protokolle sichert. Scheitert das Sichern, MUST er mit einem Fehler enden und NOT die Container ändern. Bei der ersten Einrichtung ohne vorhandene Container MUST er die Anwendung starten.

##### Scenario: Aktualisieren behält die Protokolle
- **GIVEN** die laufende Anwendung mit noch nicht gesicherten Zeilen
- **WHEN** der Betrieb sie mit dem Befehl aktualisiert und die Container dabei neu erstellt werden
- **THEN** sind die Zeilen von vorher gesichert
- **AND** die Anwendung läuft

##### Scenario: Ohne Protokollsicherung keine Aktualisierung
- **GIVEN** das Sichern der Protokolle scheitert
- **WHEN** der Betrieb aktualisieren will
- **THEN** endet der Befehl mit einem Fehler
- **AND** die laufenden Container bleiben unverändert

##### Scenario: Erste Einrichtung
- **GIVEN** es gibt noch keine Container
- **WHEN** der Betrieb den Befehl ausführt
- **THEN** läuft danach die Anwendung

#### Requirement: Begrenzte Protokolle in Docker
Die Container der Zusammenstellung SHALL ihre Protokolle in Docker nur bis zu einer festen Größe je Container vorhalten. Die Grenze MUST für jeden Dienst gelten und vom Betrieb angepasst werden können.

##### Scenario: Protokolle füllen den Datenträger nicht
- **WHEN** die Anwendung im Zielbetrieb läuft
- **THEN** gilt für die Protokolle jedes Containers eine Größengrenze

#### Requirement: Keine Geheimnisse in den Protokollen
Bei Registrierung, Bestätigung, Anmeldung mit Passwort, zweitem Faktor und Passkey, Wiederherstellungscode, Zurücksetzen und Ändern des Passworts, Verwaltung sowie beim Starten, Sichern und bei Störungen von Datenbank und Mailserver MUST NOT ein Protokoll eines Dienstes oder eine Ausgabe der Befehle für den Betrieb Passwörter, Codes, Tokens, 2FA-Schlüssel, Sitzungs-Cookies oder Zugangsdaten enthalten. Das gilt auch für gescheiterte Anfragen.

##### Scenario: Abläufe hinterlassen keine Geheimnisse
- **GIVEN** die Anwendung im Zielbetrieb
- **WHEN** die genannten Abläufe erfolgreich und fehlerhaft durchlaufen werden
- **THEN** enthält keines der Protokolle und keine Ausgabe eines der dabei verwendeten Geheimnisse

#### Requirement: Knappe Fehlermeldungen der Datenbank
Die Datenbank des Zielbetriebs SHALL Fehler ohne die Zusatzzeilen protokollieren, die Datenwerte nennen können (Einzelheiten, Hinweise und Zusammenhang). Fehlermeldung und ausgeführte Anweisung bleiben. Die Einstellung MUST NOT vom Betrieb abschaltbar sein.

##### Scenario: Gleichzeitige Registrierung nennt die Adresse in keinem Protokoll
- **GIVEN** mehrere gleichzeitige Registrierungen derselben Adresse, von denen eine an der Datenbank scheitert
- **WHEN** man die Protokolle aller Dienste liest
- **THEN** ist der Fehler der Datenbank zu erkennen
- **AND** kein Protokoll nennt die Adresse

#### Requirement: Betriebshandbuch
Das Projekt SHALL ein Betriebshandbuch enthalten. Es MUST Einrichtung, Aktualisierung, regelmäßige Aufgaben, jeden Befehl für den Betrieb mit der Bedeutung seiner Exitcodes, das Vorgehen bei jedem Alarm, bei typischen Störungen und bei einem Sicherheitsvorfall sowie die Wiederherstellung beschreiben. Befehle, die nicht in einer Testumgebung ausgeführt wurden, MUST als ungeprüft gekennzeichnet sein. Fehlt für ein beschriebenes Vorgehen eine Funktion, MUST das Handbuch die Lücke nennen. Das Handbuch MUST NOT Geheimnisse enthalten.

##### Scenario: Jeder Befehl des Betriebs steht im Handbuch
- **WHEN** man die Befehle für den Betrieb mit dem Handbuch vergleicht
- **THEN** ist jeder darin beschrieben

##### Scenario: Verweise im Handbuch stimmen
- **WHEN** man die Verweise im Handbuch auf Dateien und Abschnitte prüft
- **THEN** führt jeder zu einem vorhandenen Ziel

#### Requirement: Alle Sitzungen durch den Betrieb beenden
Das System SHALL dem Betrieb im Container der API einen Befehl bereitstellen, der die Sitzungen aller Konten beendet, mit derselben Wirkung wie [Überall abmelden](account-authentication.openspec.md). Er MUST alle Konten oder keines erfassen und die Anzahl nennen, aber MUST NOT Adressen, Kennungen oder Geheimnisse ausgeben. Er MUST mit Exitcode 0 enden, wenn er gewirkt hat, und sonst mit 2, ohne etwas zu ändern. Er MUST mit den vorhandenen Datenbankrechten der API auskommen und NOT über das Netz erreichbar sein. Passwörter, Faktoren, Passkeys und Sperren bleiben unverändert.

##### Scenario: Betrieb beendet alle Sitzungen
- **GIVEN** mehrere angemeldete Konten im Zielbetrieb
- **WHEN** der Betrieb den Befehl ausführt
- **THEN** ist innerhalb von 1 Minute niemand mehr angemeldet
- **AND** die Ausgabe nennt nur die Anzahl der Konten
- **AND** eine neue Anmeldung gelingt

##### Scenario: Sitzungen lassen sich nicht beenden
- **GIVEN** die Datenbank ist nicht erreichbar
- **WHEN** der Betrieb den Befehl ausführt
- **THEN** endet er mit Exitcode 2 ohne Geheimnisse in der Ausgabe

#### Requirement: Nachrichtenverlauf
Das System SHALL zu jeder zugestellten Nachricht, die zu einem Konto gehört, Art und Zeitpunkt der Zustellung beim Konto vermerken. Der Verlauf MUST weder Adresse noch Text noch Link noch andere Inhalte enthalten, MUST nur für den Export gelesen werden und MUST mit dem Konto gelöscht werden. Das Vermerken MUST die Zustellung nicht verzögern oder scheitern lassen; scheitert es, MUST nur das Log davon erfahren. Die Regel, dass eine zugestellte Nachricht selbst spätestens 1 Stunde nach der Zustellung nicht mehr gespeichert ist, gilt unverändert.

##### Scenario: Zugestellte Nachricht erscheint im Verlauf
- **GIVEN** ein Konto
- **WHEN** eine Nachricht zu diesem Konto zugestellt wurde
- **THEN** nennt der Verlauf Art und Zeitpunkt

##### Scenario: Verlauf enthält keine Inhalte
- **WHEN** der Verlauf gelesen wird
- **THEN** enthält er weder Adresse noch Text noch Link

##### Scenario: Zugestellte Nachricht bleibt weiterhin nicht gespeichert
- **WHEN** eine Nachricht zugestellt wurde
- **THEN** ist sie spätestens nach 1 Stunde nicht mehr gespeichert, der Verlauf bleibt

##### Scenario: Vermerken scheitert
- **GIVEN** die Datenbank lehnt den Eintrag in den Verlauf ab
- **WHEN** eine Nachricht zugestellt wird
- **THEN** gilt sie als zugestellt und wird nicht erneut versendet

##### Scenario: Verlauf endet mit dem Konto
- **GIVEN** ein Konto mit Verlauf
- **WHEN** es gelöscht wird
- **THEN** bleibt kein Eintrag des Verlaufs übrig

#### Requirement: Prüfbefehl für Löschungen
Das System SHALL dem Betrieb im Container der API einen Befehl bereitstellen. Er MUST mit Exitcode 0 enden, wenn nichts vorliegt, mit 1, wenn eine Löschung seit mehr als 1 Stunde überfällig ist oder ein Konto wegen des letzten Administrators nicht gelöscht werden konnte, und mit 2, wenn er selbst nicht prüfen kann. Die Ausgabe MUST Anzahl, Art und Alter nennen und MUST NOT Adressen, Kontokennungen oder Geheimnisse enthalten.

##### Scenario: Keine überfälligen Löschungen
- **GIVEN** nur Konten in laufender Frist
- **WHEN** der Betrieb den Prüfbefehl aufruft
- **THEN** endet er mit Exitcode 0

##### Scenario: Überfällige Löschung wird gemeldet
- **GIVEN** ein Konto, das seit mehr als 1 Stunde hätte gelöscht werden müssen
- **WHEN** der Betrieb den Prüfbefehl aufruft
- **THEN** endet er mit Exitcode 1 und nennt Anzahl und Alter
- **AND** die Ausgabe enthält keine Adresse und keine Kennung

##### Scenario: Letzter Administrator wird gemeldet
- **GIVEN** ein Konto, das wegen des letzten Administrators nicht gelöscht wurde
- **WHEN** der Betrieb den Prüfbefehl aufruft
- **THEN** endet er mit Exitcode 1

##### Scenario: Prüfung der Löschungen ist nicht möglich
- **GIVEN** die Datenbank ist nicht erreichbar
- **WHEN** der Betrieb den Prüfbefehl aufruft
- **THEN** endet er mit Exitcode 2 ohne Geheimnisse in der Ausgabe
