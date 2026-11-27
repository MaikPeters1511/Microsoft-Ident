# 0008 – Zielbetrieb in Containern mit Docker Compose

Status: angenommen (2026-11-27)

## Kontext
Die Anwendung lief nur in der lokalen Entwicklung. Der Anbieter für den Betrieb ist offen; geplant sind ein internes Netz und ein eigener Mailserver ([Spec](../../UserStories/specs/production-runtime.openspec.md)).

## Entscheidung
- **Docker Compose** (`deploy/`) mit Eingang, API, PostgreSQL und einem Schemaschritt. Das läuft auf jedem Server mit Docker und legt keinen Anbieter fest.
- **nginx ohne Root-Rechte als Eingang:** liefert den Angular-Build aus, beendet TLS und leitet `/api` weiter. Er löst den Namen der API laufend auf, damit eine neu erstellte API erreichbar bleibt.
- **Schema als eigener Schritt:** dasselbe API-Image mit dem Befehl `migrate`. Die API startet erst nach dessen Erfolg und ändert außerhalb der Entwicklung nie selbst das Schema.
- **Vertrauen in genau eine Adresse:** Der Eingang hat eine feste Adresse außerhalb des automatisch vergebenen Bereichs. Nur von ihr übernimmt die API Besucheradresse und Protokoll, und er überschreibt die Angaben der Besucher. Das sind zwei Schutzschichten: In der Gegenprobe blieb die Begrenzung wirksam, solange nur eine davon geschwächt war.
- **Gesundheit über einen eigenen internen Port,** den der Eingang nicht weiterleitet. Der Befehl `healthcheck` prüft ihn aus dem Container.
- **Geheimnisse als Dateien** unter `/run/secrets`. Beim Start prüft die API alle Pflichteinstellungen und nennt nur ihre Namen.
- **Interne Zertifizierungsstelle:** Ihr Zertifikat wird beim Start zu den Systemzertifikaten hinzugefügt (`SSL_CERT_FILE`).
- **Widerrufsprüfung bleibt an** (Entscheidung „Mit Sperrliste“): Der Mailversand verlangt eine per HTTP abrufbare Sperrliste. Ohne sie wird nichts versendet.

## Verworfen
- Dienste eines bestimmten Anbieters (Hosting offen).
- Oberfläche aus der API ausliefern (vermischt Aufgaben).
- Migration beim Start der API (Fehler träfen den laufenden Dienst, mehrere Instanzen kämen sich in die Quere).
- Einstellung zum Abschalten der Widerrufsprüfung (ein widerrufenes Zertifikat würde akzeptiert).

## Konsequenzen
- Der Betrieb braucht einen internen DNS-Namen, ein Zertifikat dafür und eine Zertifizierungsstelle mit Sperrliste für das Zertifikat des Mailservers. Ob die vorhandene Stelle das erfüllt, ist nicht geprüft.
- Fehlt die Sperrliste, zeigt sich das erst beim Versand und nur im Log; der Start gelingt.
- Eine Instanz je Dienst. Rate Limit und Mailgrenze zählen je API-Instanz.
- Getestet auf arm64 mit Docker Desktop. Docker Desktop reicht nicht die echten Adressen der Besucher durch; auf einem Linux-Server ist das nachzuprüfen.
- Die Betriebstests (`Tests/Deployment`) gehören nicht zu `App.slnx`; `scripts/verify.sh` führt sie aus.
