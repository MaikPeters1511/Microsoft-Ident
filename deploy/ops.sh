#!/usr/bin/env bash
# Sicherung, Prüfung, Wiederherstellung und Protokolle auf dem Server.
#   deploy/ops.sh backup
#   deploy/ops.sh check
#   deploy/ops.sh restore <Name der Sicherung> [--confirm]
#   deploy/ops.sh logs
#   deploy/ops.sh logs-check
#   deploy/ops.sh update        starten und aktualisieren; sichert vorher die Protokolle
# Andere Compose-Optionen hinter "--"; ohne Angabe gelten deploy/compose.yaml und deploy/.env.
set -uo pipefail
cd "$(dirname "$0")/.." || exit 2

arguments=()
while [ $# -gt 0 ] && [ "$1" != "--" ]; do arguments+=("$1"); shift; done
if [ $# -gt 0 ]; then shift; fi
compose=("$@")
if [ ${#compose[@]} -eq 0 ]; then compose=(-f deploy/compose.yaml --env-file deploy/.env); fi
dc() { docker compose "${compose[@]}" "$@"; }
source deploy/logs.sh

case "${arguments[0]:-}" in
  backup)
    dc run --rm --no-deps -T backup
    ;;
  check)
    output=$(dc run --rm --no-deps -T backup-check 2>&1)
    code=$?
    printf '%s\n' "$output"
    # Nur das Ergebnis des Skripts zählt. Scheitert schon Docker (etwa am fehlenden Ordner), ist nichts geprüft.
    if ! grep -qx "backup-check: result=$code" <<<"$output"; then
      echo "Prüfung nicht möglich."
      exit 2
    fi
    exit "$code"
    ;;
  logs)
    logs_export
    ;;
  logs-check)
    logs_check
    ;;
  update)
    # Erst bauen (ändert keine Container), dann unmittelbar vor dem Neuerstellen die Protokolle sichern.
    dc build || exit 1
    if ! logs_export; then
      echo "Nicht aktualisiert: Die Protokolle konnten nicht gesichert werden."
      exit 1
    fi
    dc up -d --wait
    ;;
  restore)
    if [ ${#arguments[@]} -lt 2 ]; then echo "Name der Sicherung fehlt."; exit 1; fi
    dc up -d --wait db || exit 1
    # Das Volume der Schlüssel gehört nur dann dem Benutzer der Anwendung, wenn ihr Image es zuerst einhängt.
    dc run --rm --no-deps -T --entrypoint true api || exit 1
    dc run --rm --no-deps -T restore "${arguments[@]:1}"
    ;;
  *)
    echo "Aufruf: deploy/ops.sh backup | check | restore <Name> [--confirm] | logs | logs-check | update"
    exit 2
    ;;
esac
