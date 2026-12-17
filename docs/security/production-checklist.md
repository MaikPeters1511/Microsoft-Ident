# Vor einem Produktivbetrieb

**Die Anwendung ist noch nicht produktionsreif.** Etappe 1 (Lauffähigkeit im Zielbetrieb) ist abgenommen (2026-11-27). Etappe 2 (Härtung) ist abgenommen (2026-11-27). Etappe 3 (Zuverlässigkeit) ist abgenommen (2026-11-28). Etappe 4a (Sicherung und Wiederherstellung) ist abgenommen (2026-11-28). Etappe 4b (Protokolle und Betriebshandbuch) ist abgenommen (2026-11-28). Etappe 4c ist offen.

## Etappe 1: abgenommen ([Spec](../../UserStories/specs/production-runtime.openspec.md), [ADR 0008](../adr/0008-zielbetrieb-mit-compose.md))
- Container mit HTTPS-Eingang; von außen ist nur er erreichbar.
- Besucheradresse nur vom konfigurierten Eingang, damit das Rate Limit je Besucher gilt.
- Prüfung der Pflichteinstellungen beim Start (`App:PublicUrl`, `Passkeys:ServerDomain`, `AllowedHosts` und weitere).
- Datenbankschema als eigener Schritt.
- Mailversand nur verschlüsselt, mit Zertifikats- und Widerrufsprüfung, Anmeldung optional, Geheimnisse als Dateien.
- Interne Gesundheitsprüfungen.

## Vom Betrieb zu erfüllen oder zu prüfen
- Interner DNS-Name und Zertifikat. **Eine spätere Änderung der Domain macht Passkeys unbrauchbar.**
- **Sperrliste per HTTP** für das Zertifikat des Mailservers. Ob die Zertifizierungsstelle sie anbietet, ist nicht geprüft. Nach der Einrichtung eine echte Nachricht auslösen und das Log prüfen.
- Auf dem Linux-Server prüfen, dass die API die echten Adressen der Besucher sieht (unter Docker Desktop nicht prüfbar).
- Passkeys im Zielbetrieb mit echten Geräten prüfen.
- Getestet ist nur arm64.

## Etappe 2: abgenommen ([Spec](../../UserStories/specs/production-runtime.openspec.md), [ADR 0009](../adr/0009-haertung-des-zielbetriebs.md))
- Data-Protection-Schlüssel mit einem Zertifikat des Betriebs verschlüsselt; ohne passendes Zertifikat kein Start.
- Content-Security-Policy ohne `unsafe-*`, HSTS, `X-Content-Type-Options`, `Referrer-Policy`, `frame-ancestors`.
- Getrennte Datenbankkonten; die API kann das Admin-Protokoll nur ergänzen.
- Datenbankverbindung nur mit TLS und vollständiger Prüfung.
- Container ohne Root und Capabilities, nur lesbar, mit Grenzen.

**Vom Betrieb zu erfüllen:** Datenbank- und Schlüsselzertifikat bereitstellen, Ablauf des Datenbankzertifikats überwachen, Schlüsselzertifikate (auch frühere) getrennt sichern.

**Verbleibende Reste:**
- Verwalterkonto, `app_owner` und Zugriff auf den Server können das Admin-Protokoll ändern.
- Die Verbindung zwischen Eingang und API ist im Netz der Container unverschlüsselt.
- Die Geheimnisdateien müssen für die Benutzer der Container lesbar sein; den Ordner selbst schützen.
- Volumes sind nicht verschlüsselt.
- Ressourcengrenzen sind nur unter den Betriebstests gemessen, nicht unter Last.

## Etappe 3: abgenommen ([Spec](../../UserStories/specs/production-runtime.openspec.md), [ADR 0010](../adr/0010-dauerhafte-zustellung.md))
- Nachrichten überstehen Neustarts und werden bis zu 24 Stunden wiederholt; gespeichert ohne Passwörter, Tokens und Links.
- `delivery-check`, `delivery-retry`, `delivery-discard`.
- Gescheiterte Registrierungen werden ohne Adresse vermerkt.

**Vom Betrieb zu erfüllen:** `delivery-check` regelmäßig aufrufen und jeden Exitcode ungleich 0 alarmieren. **Ohne das alarmiert niemand.**

**Verbleibende Reste:**
- Eine Nachricht, deren Speichern scheitert, fehlt; nur das Log nennt es.
- Nachricht und Änderung liegen nicht in einer Transaktion; doppelte Zustellung ist möglich.
- Registrierungen und anonyme Anforderungen gehen bei einem Neustart verloren.
- Empfängeradressen stehen in der Datenbank.
- Nur eine API-Instanz.

## Etappe 4a: abgenommen ([Spec](../../UserStories/specs/production-runtime.openspec.md), [ADR 0011](../adr/0011-sicherung-und-wiederherstellung.md))
- Verschlüsselte, signierte Sicherung von Datenbank **und** Schlüssel-Volume mit **getesteter** Wiederherstellung.
- `deploy/ops.sh backup`, `check`, `restore`.

**Vom Betrieb zu erfüllen:** Schlüssel erzeugen und den privaten Entschlüsselungsschlüssel getrennt aufbewahren, Sicherung und Prüfung täglich aufrufen und alarmieren, Sicherungen auf ein anderes Gerät bringen, Zertifikate und Geheimnisse getrennt sichern, Wiederherstellung proben. **Ohne das gibt es keine Sicherung.**

**Verbleibende Reste:** übernommener Server, Löschen im Zielordner, alter Datenstand nach der Wiederherstellung (Prüfliste in der README), Linux-Dateirechte ungeprüft.

## Behoben: Tokens im Protokoll des Eingangs (2026-11-28, Review H2)
Wurde ein früherer Stand betrieben: Kopien der Protokolle des Eingangs löschen (siehe [Betriebshandbuch](../betrieb/handbuch.md#protokolle-aus-früheren-ständen)). Rest: kritische Fehlermeldungen außerhalb von `/api/` könnten die ganze Adresse nennen.

## Etappe 4b: abgenommen ([Spec](../../UserStories/specs/production-runtime.openspec.md), [ADR 0012](../adr/0012-protokolle-und-handbuch.md))
- Protokolle sichern, nach 14 Tagen löschen, prüfen; Größengrenze in Docker; knappe Datenbankmeldungen; [Betriebshandbuch](../betrieb/handbuch.md).

**Vom Betrieb zu erfüllen:** `deploy/ops.sh logs` stündlich und `logs-check` aufrufen, alarmieren, mit `deploy/ops.sh update` aktualisieren, `LOG_DIR` schützen, Datenschutz und Frist beurteilen.

**Verbleibende Reste:** Zeilen können unbemerkt fehlen; Dateien nicht manipulationssicher; einzelne Datenbankmeldungen nennen Werte; im Handbuch als ungeprüft markierte Befehle; Linux ungeprüft.

## Konto löschen und Datenexport (Stufe 22, [Spec](../../UserStories/specs/account-deletion-export.openspec.md) bzw. nach der Abnahme in [account-authentication](../../UserStories/specs/account-authentication.openspec.md), [ADR 0013](../adr/0013-konto-loeschen.md))
- Inhaber laden ihre Daten herunter und beantragen die Löschung ihres Kontos mit 14 Tagen Bedenkzeit; der Dienst der API löscht stündlich; `account-deletions-check` meldet Ausbleibendes ([Betriebshandbuch](../betrieb/handbuch.md#konten-löschen-und-datenexport)).

**Vom Betrieb zu erfüllen:** `account-deletions-check` stündlich aufrufen und alarmieren; Sicherungen und deren Kopien nach Ablauf der Aufbewahrungsfrist beseitigen; nach einer Wiederherstellung die seitdem gelöschten Konten erneut löschen.

**Verbleibende Reste:**
- Sicherungen enthalten gelöschte Konten bis zum Ablauf ihrer Frist; **es gibt keinen Befehl, der nach einer Wiederherstellung gelöschte Konten erneut löscht** (nur die Kennungen im Protokoll).
- Der Nachrichtenverlauf ist nicht der Größe nach begrenzt; er wächst mit jeder Nachricht, bis das Konto gelöscht wird.
- Das Admin-Protokoll behält Einträge zu gelöschten Konten, nur mit der Kennung.
- Ein ausgeliefertes Exportdokument liegt beim Empfänger.
- Die Löschung wird nicht im Admin-Protokoll vermerkt; das Log der Anwendung nennt die Kennung.

## Etappe 4c: Lasttest und Zeitmessungen (offen, braucht den Zielserver)
- Lasttest. Mailgrenze und Rate Limit zählen je API-Instanz. Dabei auch Ressourcengrenzen und die Größengrenze der Protokolle prüfen.
- **Zeitunterschiede (Review L2, L6, M4)** auf der Zielumgebung neu messen, auch unter Last: Das Zeitfenster von 100 ms wirkt nur, solange eine Prüfung dort kürzer arbeitet. Bei gleichzeitigen Anmeldeversuchen bleibt lokal ein kleiner Rest. Bei M4 registrieren und dann anmelden (Adresse vergeben gegen frei) sowie falsches gegen richtiges Passwort bei unbestätigtem und gesperrtem Konto vergleichen.

## Unabhängig von den Etappen
- **Manuelle Prüfungen sind offen** ([Prüfliste](../manual-tests.md), Stand 2026-11-28): Nur P1 (Passkey in Chrome mit Touch ID) ist bestanden. Offen sind Safari, Sicherheitsschlüssel oder Telefon, Authenticator-App, **VoiceOver** und das Nordlicht auf echten Geräten; Prüfungen auf dem Handy brauchen einen erreichbaren Server. Die Haupt-Spec wurde auf Entscheidung des Product Owners ohne sie abgenommen. Auch die Tastaturbedienung der neu gestalteten Oberfläche wurde nur automatisch geprüft (Registrierung und Anmeldung).
- **Administration:** Bei der Ersteinrichtung vor dem Neustart die Faktoren des konfigurierten Kontos prüfen, danach die Adresse aus der Konfiguration entfernen, mindestens zwei Administratoren. Vor jeder Beförderung klären, wem die vorhandenen Faktoren gehören (Restrisiko zu M3). Bestehende Administratoren ohne zweiten Faktor aus früheren Ständen bereinigen. Den Notfallweg aus der README einplanen.
- **Datenschutz:** Für Adressen ohne Konto werden 24 Stunden lang pseudonyme Zählstände gespeichert (`UnknownSignIns`, ADR 0006).
- **Bootstrap 6** ist eine Alpha-Version (ADR 0004).
- **Manuelle Prüfungen** aus [manual-tests.md](../manual-tests.md) durchführen.
- Offene Befunde aus [review-2026-11.md](review-2026-11.md) entscheiden.
