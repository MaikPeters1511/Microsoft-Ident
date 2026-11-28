# 0011 – Sicherung und Wiederherstellung

Status: angenommen (2026-11-28)

## Kontext
Der Zielbetrieb hatte keine Datensicherung. Datenbank, Data-Protection-Schlüssel und deren Zertifikate gehören zusammen ([Spec](../../UserStories/specs/production-runtime.openspec.md)).

## Entscheidungen des Product Owners
- Etappe 4 geteilt; höchstens 24 Stunden Datenverlust; wählbarer Ordner; verschlüsselt und signiert.
- **GnuPG** statt OpenSSL mit Zertifikaten.
- **Eigenes Datenbankkonto, das nur lesen darf.**

## Entscheidung
- **Nur vorhandene Bausteine:** `pg_dump`, `pg_restore`, GnuPG aus `postgres:18.6`, drei Skripte, ein Compose-Profil und das Hostskript `deploy/ops.sh`. Kein neues Paket oder Image.
- **Format:** Ordner mit zwei verschlüsselten Dateien, einem Manifest (Name, Zeitpunkt, Prüfsummen, Größen) und dessen abgetrennter Signatur. Der Zeitpunkt muss zum Namen passen. Der Ordner entsteht unter einem Zwischennamen und wird erst vollständig umbenannt.
- **Prüfung vor jeder Änderung:** Arbeitskopie, Signatur nur gegen den angegebenen Schlüssel, Prüfsummen, vollständiger Probelauf des Entschlüsselns, leeres Ziel.
- **Wiederherstellung alles oder nichts** für die Datenbank (eine Transaktion). Eine Markierung `app_restore` verhindert den Start eines halben oder nicht zurückgesetzten Stands: Der Schemaschritt lehnt `incomplete` ab, die API startet nicht, solange die Tabelle existiert.
- **Zurücksetzen im Schemaschritt** (Infrastructure), also passend zum aktuellen Schema: neue Security Stamps, gespeicherte Nachrichten und Vermerke gelöscht, Markierung entfernt, in einer Transaktion.
- **Wartezeit von 61 Sekunden davor:** Identity prüft den Security Stamp eines Cookies erst, wenn es älter als das Prüfintervall ist (höchstens 1 Minute). Ohne Wartezeit blieb im Test eine kurz vorher begonnene Sitzung gültig.

## Messwerte beim Planen
| Versuch | Ergebnis |
|---|---|
| `openssl cms -decrypt`, 256 MiB Daten | etwa 1,1 GiB laut Containerzähler |
| `openssl cms -decrypt`, 1 GiB, Grenze 256 MiB | abgebrochen |
| GnuPG, 1 GiB hin und zurück, Grenze 256 MiB | Spitze etwa 18 MB |
| GnuPG bei veränderten Daten | Fehler erst, nachdem schon Klartext ausgegeben war |

## Verworfen
OpenSSL (Speicherbedarf); eigenes Containerformat mit Teilstücken (eigene Konstruktion); Sicherung mit `app_owner` (zu viele Rechte) oder `app_api` (kann nicht vollständig lesen, hätte ein weiteres Recht gebraucht); Zurücksetzen per SQL im Wiederherstellungsskript (müsste zu jedem älteren Schema passen); ein Prüfintervall oder eine Wartezeit als Einstellung.

## Folgen und Grenzen
Siehe [Betriebshandbuch](../betrieb/handbuch.md#wiederherstellung). Vor allem: Die Signatur schützt nicht vor einem übernommenen Server und nicht vor dem Löschen im Zielordner; der private Entschlüsselungsschlüssel ist ein einzelner Punkt des Verlusts; ein wiederhergestellter Stand belebt alte Passwörter, Faktoren und Wiederherstellungscodes. Eine zweite API-Instanz ist weiterhin nicht vorgesehen.
