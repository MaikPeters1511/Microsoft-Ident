#!/usr/bin/env bash
# Schreibt eine verschlüsselte und signierte Sicherung nach /backup. Nichts Unverschlüsseltes wird gespeichert.
set -uo pipefail
source /opt/backup/lib.sh

days=${BACKUP_RETENTION_DAYS-14}
[[ $days =~ ^[1-9][0-9]{0,3}$ ]] || fail "BACKUP_RETENTION_DAYS muss eine ganze Zahl von 1 bis 9999 sein."
[ -d /backup ] && [ -w /backup ] || fail "BACKUP_DIR ist für den Benutzer 1654 nicht beschreibbar."
use_keyring || fail "Kein Arbeitsverzeichnis für GnuPG."
gpgq --import /run/secrets/backup_signing.key && printf x | gpgq --detach-sign >/dev/null \
  || fail "backup_signing.key fehlt oder ist unbrauchbar (privater Schlüssel zum Signieren ohne Passwort)."
encrypt() { gpgq --trust-model always --compress-algo none --recipient-file /run/secrets/backup_encryption.pub --encrypt; }
printf x | encrypt >/dev/null || fail "backup_encryption.pub fehlt oder ist unbrauchbar (öffentlicher Schlüssel)."
compgen -G '/keys/key-*.xml' >/dev/null || fail "Es gibt keine Schlüssel der Anwendung zu sichern."

created=$(date -u +%Y%m%dT%H%M%SZ)
name="app-backup-$created"
[ ! -e "/backup/$name" ] || fail "$name gibt es schon."
work=$(mktemp -d "/backup/.partial-$name.XXXXXX") || fail "Im Zielordner lässt sich nichts anlegen."
trap '[ -d "$work" ] && delete_backup "$work"' EXIT

PGPASSWORD=$(cat /run/secrets/db_backup_password)
export PGPASSWORD
# Zuerst die Datenbank, dann die Schlüssel: Schlüssel kommen nur hinzu, so sind alle benötigten enthalten.
# Fehlertexte können Datenwerte enthalten und werden deshalb nicht ausgegeben.
pg_dump --format=custom 2>/dev/null | encrypt >"$work/db.dump.gpg" \
  || fail "Datenbank konnte nicht gesichert werden (Verbindung, Konto app_backup und Rechte prüfen)."
tar -C /keys -cf - . 2>/dev/null | encrypt >"$work/keys.tar.gpg" || fail "Die Schlüssel konnten nicht gesichert werden."
manifest_text "$work" "$name" "$created" >"$work/manifest" || fail "Prüfsummen konnten nicht gebildet werden."
gpgq --detach-sign --output "$work/manifest.sig" "$work/manifest" || fail "Die Sicherung konnte nicht signiert werden."
sync
chmod 0755 "$work" && mv -T "$work" "/backup/$name" || fail "Die Sicherung konnte nicht abgelegt werden."
printf 'Sicherung erstellt: %s\n' "$name"

# Erst nach der neuen Sicherung aufräumen, und nur, was eindeutig von hier stammt. Die neue bleibt immer.
now=$(date -u +%s)
limit=$((days * 86400))
failed=0
shopt -s nullglob
for path in /backup/app-backup-* /backup/.partial-app-backup-*; do
  base=${path##*/}
  if [[ $base =~ $NAME_PATTERN ]]; then
    stamp=${base#app-backup-}
    [ "$base" != "$name" ] && is_own_backup "$path" "$base" || continue
  elif [[ $base =~ ^\.partial-app-backup-([0-9]{8}T[0-9]{6}Z)\.[A-Za-z0-9]{6}$ ]]; then
    stamp=${BASH_REMATCH[1]} # Rest eines abgebrochenen Laufs
    [ -d "$path" ] && [ ! -L "$path" ] && only_known_files "$path" || continue
  else
    continue
  fi
  created_at=$(epoch "$stamp" 2>/dev/null) || continue
  [ $((now - created_at)) -gt "$limit" ] || continue
  if delete_backup "$path" 2>/dev/null; then
    printf 'Abgelaufen und gelöscht: %s\n' "$base"
  else
    printf 'Konnte nicht gelöscht werden: %s\n' "$base"
    failed=1
  fi
done
exit "$failed"
