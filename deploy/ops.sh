#!/usr/bin/env bash
# Sicherung, Prüfung und Wiederherstellung auf dem Server.
#   deploy/ops.sh backup
#   deploy/ops.sh check
#   deploy/ops.sh restore <Name der Sicherung> [--confirm]
# Andere Compose-Optionen hinter "--"; ohne Angabe gelten deploy/compose.yaml und deploy/.env.
set -uo pipefail
cd "$(dirname "$0")/.." || exit 2

arguments=()
while [ $# -gt 0 ] && [ "$1" != "--" ]; do arguments+=("$1"); shift; done
if [ $# -gt 0 ]; then shift; fi
compose=("$@")
if [ ${#compose[@]} -eq 0 ]; then compose=(-f deploy/compose.yaml --env-file deploy/.env); fi
dc() { docker compose "${compose[@]}" "$@"; }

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
  restore)
    if [ ${#arguments[@]} -lt 2 ]; then echo "Name der Sicherung fehlt."; exit 1; fi
    dc up -d --wait db || exit 1
    # Das Volume der Schlüssel gehört nur dann dem Benutzer der Anwendung, wenn ihr Image es zuerst einhängt.
    dc run --rm --no-deps -T --entrypoint true api || exit 1
    dc run --rm --no-deps -T restore "${arguments[@]:1}"
    ;;
  *)
    echo "Aufruf: deploy/ops.sh backup | check | restore <Name> [--confirm]"
    exit 2
    ;;
esac
