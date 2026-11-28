#!/usr/bin/env bash
# Prüft die neueste Sicherung. 0 in Ordnung, 1 zu alt, fehlend oder nicht vertrauenswürdig, 2 nicht prüfbar.
set -uo pipefail
source /opt/backup/lib.sh
# deploy/ops.sh erkennt an dieser Zeile, dass das Skript selbst geurteilt hat.
trap 'printf "backup-check: result=%s\n" "$?"' EXIT

MAX_AGE=$((26 * 3600))
CLOCK_SKEW=300

[ -d /backup ] && [ -r /backup ] && [ -x /backup ] || { echo "BACKUP_DIR ist nicht lesbar."; exit 2; }
latest=""
shopt -s nullglob
for path in /backup/app-backup-*; do
  base=${path##*/}
  [[ $base =~ $NAME_PATTERN ]] && [[ $base > $latest ]] && latest=$base
done
[ -n "$latest" ] || { echo "Keine Sicherung vorhanden."; exit 1; }

verify_backup "/backup/$latest" "$latest" /run/secrets/backup_signing.pub
case $? in
  0) ;;
  2) echo "Prüfung nicht möglich: $REASON."; exit 2 ;;
  *) echo "Neueste Sicherung $latest ist nicht vertrauenswürdig: $REASON."; exit 1 ;;
esac

age=$(($(date -u +%s) - $(epoch "$CREATED")))
if [ "$age" -lt $((-CLOCK_SKEW)) ]; then
  echo "Neueste Sicherung $latest trägt einen Zeitpunkt in der Zukunft."
  exit 1
fi
if [ "$age" -gt "$MAX_AGE" ]; then
  echo "Neueste Sicherung $latest ist zu alt (Alter $((age / 3600)) Stunden, erlaubt 26)."
  exit 1
fi
echo "Sicherung in Ordnung: $latest, Alter $((age / 3600)) Stunden."
