#!/usr/bin/env bash
# Stellt eine Sicherung in eine leere Umgebung wieder her. Ohne --confirm wird nur geprüft.
set -uo pipefail
source /opt/backup/lib.sh

name=${1:-}
confirm=${2:-}
[[ $name =~ $NAME_PATTERN ]] || fail "Das ist kein Name einer Sicherung (app-backup-JJJJMMTTThhmmssZ)."
[ -z "$confirm" ] || [ "$confirm" = "--confirm" ] || fail "Unbekannte Angabe. Erlaubt ist nur --confirm."
[ -d "/backup/$name" ] && [ ! -L "/backup/$name" ] || fail "Die Sicherung $name gibt es nicht."
has_layout "/backup/$name" || fail "Die Sicherung wird abgelehnt: unvollständig oder mit fremden Dateien."

# Erst kopieren, dann die Kopie prüfen und verwenden: So lässt sich nach der Prüfung nichts austauschen.
work=$(mktemp -d /var/tmp/restore.XXXXXX) || fail "Kein Arbeitsverzeichnis."
trap 'delete_backup "$work"' EXIT
for file in "${ALL_FILES[@]}"; do
  cp -P -- "/backup/$name/$file" "$work/$file" || fail "Die Sicherung ist nicht lesbar."
done
verify_backup "$work" "$name" /run/secrets/restore_signing.pub || fail "Die Sicherung wird abgelehnt: $REASON."

use_keyring || fail "Kein Arbeitsverzeichnis für GnuPG."
gpgq --import /run/secrets/restore_decryption.key || fail "restore_decryption.key ist unbrauchbar."
unlock=()
[ -s /run/secrets/restore_passphrase ] && unlock=(--pinentry-mode loopback --passphrase-file /run/secrets/restore_passphrase)
decrypt() { gpgq ${unlock[@]+"${unlock[@]}"} --decrypt "$work/$1"; }
# Vollständiger Probelauf, bevor am Ziel irgendetwas geschieht.
for file in "${FILES[@]}"; do
  decrypt "$file" >/dev/null || fail "Die Sicherung lässt sich nicht entschlüsseln (Schlüssel und Passwort prüfen)."
done

age=$(($(date -u +%s) - $(epoch "$CREATED")))
printf 'Sicherung vom %s (UTC), Alter %s Stunden. Herkunft und Unversehrtheit sind geprüft.\n' \
  "$(date -u -d "@$(epoch "$CREATED")" '+%Y-%m-%d %H:%M:%S')" $((age / 3600))

PGPASSWORD=$(cat /run/secrets/db_owner_password)
export PGPASSWORD
relations=$(psql -X -tA -c "SELECT count(*) FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace
  WHERE n.nspname NOT IN ('pg_catalog','information_schema','pg_toast')" 2>/dev/null) \
  || fail "Die Datenbank des Ziels ist nicht erreichbar."
[ "$relations" = "0" ] || fail "Abgelehnt: Die Datenbank des Ziels ist nicht leer. Nichts wurde geändert."
existing=$(ls -A /keys) || fail "Die Schlüssel des Ziels sind nicht lesbar."
[ -z "$existing" ] || fail "Abgelehnt: Das Ziel enthält schon Schlüssel der Anwendung. Nichts wurde geändert."

if [ "$confirm" != "--confirm" ]; then
  echo "Noch nichts geändert. Prüfen Sie den Zeitpunkt und wiederholen Sie den Befehl mit --confirm."
  exit 0
fi
# Ab hier ändert sich das Ziel. Die Markierung verhindert den Start, bis alles da und zurückgesetzt ist.
psql -X -q -v ON_ERROR_STOP=1 -c "CREATE TABLE app_restore(state text NOT NULL);
  INSERT INTO app_restore VALUES ('incomplete')" >/dev/null 2>&1 || fail "Die Wiederherstellung konnte nicht beginnen."
broken="Die Wiederherstellung ist gescheitert. Das Ziel ist unbrauchbar und muss neu angelegt werden."
decrypt keys.tar.gpg | tar -C /keys -xf - --no-same-owner --no-overwrite-dir 2>/dev/null || fail "$broken"
# Alles oder nichts. Fehlertexte können Datenwerte enthalten und werden nicht ausgegeben.
decrypt db.dump.gpg | pg_restore --single-transaction --exit-on-error --no-owner --no-privileges -d "$PGDATABASE" 2>/dev/null \
  || fail "$broken"
psql -X -q -v ON_ERROR_STOP=1 -c "UPDATE app_restore SET state = 'reset-pending'" >/dev/null 2>&1 || fail "$broken"
echo "Wiederhergestellt. Jetzt die Anwendung mit dem Startbefehl starten."
echo "Der Schemaschritt macht dabei alle Sitzungen und Links ungültig und verwirft gespeicherte Nachrichten."
