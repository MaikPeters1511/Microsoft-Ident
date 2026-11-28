# 0012 – Protokolle und Betriebshandbuch

Status: angenommen (2026-11-28)

## Kontext
Die Zusammenstellung legte für ihre Protokolle weder Größe noch Frist fest, und beim Neuerstellen eines Containers verschwanden sie ([Spec](../../UserStories/specs/production-runtime.openspec.md)).

## Entscheidungen des Product Owners
- Lasttest und Zeitmessungen später (Etappe 4c), sobald es einen Zielserver gibt.
- 14 Tage; **eigener Befehl** statt journald oder zentralem Dienst; Schutz nur über Dateirechte.
- Datenbank protokolliert knapp; Browserkennung und Konto-ID bleiben und werden benannt.

## Entscheidung
- **Hostskript** `deploy/logs.sh` über `deploy/ops.sh`, mit `docker compose logs`. Kein Container erhält Zugriff auf Docker. Bash 3.2 ohne GNU-Werkzeuge, damit es auf Linux und macOS läuft.
- **Keine Sperre:** Der gespeicherte Stand ist die Startzeit eines erfolgreichen Laufs, gelesen wird ab Stand minus 60 Sekunden, jede Datei hat einen eigenen Namen. Gleichzeitige Läufe ergeben höchstens doppelte Zeilen; nach einem Absturz blockiert nichts.
- **Alter aus dem Dateinamen** und Stand aus der Datei, nicht aus Angaben des Dateisystems.
- **`update`** baut zuerst, sichert dann die Protokolle und erstellt erst danach Container neu.
- **Größengrenze** je Container mit dem Treiber `local`.
- **`log_error_verbosity=terse`:** Beim Planen nachgestellt, nannte das Datenbankprotokoll bei gleichzeitiger Registrierung die E-Mail-Adresse (`DETAIL: Key (…)=(…)`). Die Anwendung fängt den Fehler ab, das Protokoll der Datenbank entsteht vorher.

## Verworfen
journald (hier nicht testbar, Frist gilt für das ganze Systemprotokoll); zentraler Log-Dienst (neue Images, eigener Zugriffsschutz); Sperre (kann nach einem Absturz alle Sicherungen blockieren); Verschlüsselung der Protokolldateien (Fehlersuche nur mit dem getrennt verwahrten Schlüssel); Vermeiden nur dieses einen Datenbankfehlers in der Anwendung (andere Fehler nennten weiter Werte).

## Folgen und Grenzen
Zeilen können nach Absturz, Neuerstellen ohne `update` oder durch die Größengrenze unbemerkt fehlen; die Dateien sind nicht manipulationssicher; die Frist gilt nur bei laufendem Aufruf; manche Datenbankmeldungen nennen weiterhin Werte. Siehe [Betriebshandbuch](../betrieb/handbuch.md#protokolle-und-datenschutz).
