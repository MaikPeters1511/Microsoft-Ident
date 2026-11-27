# Vor einem Produktivbetrieb

**Die Anwendung ist noch nicht produktionsreif.** Etappe 1 (Lauffähigkeit im Zielbetrieb) ist abgenommen (2026-11-27). Etappe 2 (Härtung) ist umgesetzt, aber noch nicht abgenommen. Die Etappen 3 und 4 sind offen.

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

## Etappe 2: umgesetzt, noch nicht abgenommen ([Spec](../../UserStories/production-hardening.openspec.md), [ADR 0009](../adr/0009-haertung-des-zielbetriebs.md))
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

## Etappe 3: Zuverlässigkeit
- **Mail:** dauerhafte Zustellung. Offene Nachrichten überstehen keinen Neustart. Eine Outbox wurde früher abgelehnt und ist neu zu entscheiden; Passwörter dürfen nie im Klartext gespeichert werden.
- Endgültig gescheiterte Zustellungen alarmieren (Log „moved to the error queue“).
- **Gescheiterte Registrierungen alarmieren:** Sie werden erst nach der Antwort verarbeitet; ein Fehler steht nur im Log (ADR 0007).

## Etappe 4: Betrieb
- Sicherung von Datenbank **und** Schlüssel-Volume mit **getesteter** Wiederherstellung.
- Logs und Telemetrie: Zugriffsschutz und Aufbewahrungsdauer.
- Betriebshandbuch.
- Lasttest. Mailgrenze und Rate Limit zählen je API-Instanz.
- **Zeitunterschiede (Review L2, L6, M4)** auf der Zielumgebung neu messen, auch unter Last: Das Zeitfenster von 100 ms wirkt nur, solange eine Prüfung dort kürzer arbeitet. Bei gleichzeitigen Anmeldeversuchen bleibt lokal ein kleiner Rest. Bei M4 registrieren und dann anmelden (Adresse vergeben gegen frei) sowie falsches gegen richtiges Passwort bei unbestätigtem und gesperrtem Konto vergleichen.

## Unabhängig von den Etappen
- **Administration:** Bei der Ersteinrichtung vor dem Neustart die Faktoren des konfigurierten Kontos prüfen, danach die Adresse aus der Konfiguration entfernen, mindestens zwei Administratoren. Vor jeder Beförderung klären, wem die vorhandenen Faktoren gehören (Restrisiko zu M3). Bestehende Administratoren ohne zweiten Faktor aus früheren Ständen bereinigen. Den Notfallweg aus der README einplanen.
- **Datenschutz:** Für Adressen ohne Konto werden 24 Stunden lang pseudonyme Zählstände gespeichert (`UnknownSignIns`, ADR 0006).
- **Bootstrap 6** ist eine Alpha-Version (ADR 0004).
- **Manuelle Prüfungen** aus [manual-tests.md](../manual-tests.md) durchführen.
- Offene Befunde aus [review-2026-11.md](review-2026-11.md) entscheiden.
