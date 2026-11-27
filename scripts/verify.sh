#!/usr/bin/env bash
# Prüft alles lokal: Build, alle Tests, Frontend und die Betriebstests (brauchen Docker, einige Minuten).
set -euo pipefail
cd "$(dirname "$0")/.."

done_steps=()
current="Vorbereitung"

summary() {
  local code=$?
  echo
  for step in ${done_steps[@]+"${done_steps[@]}"}; do echo "ok      $step"; done
  if [ "$code" -ne 0 ]; then echo "FEHLER  $current"; fi
}
trap summary EXIT

step() {
  current="$1"
  shift
  echo "== $current"
  "$@"
  done_steps+=("$current")
}

# Die Tests brauchen Port 4200. Eine laufende Entwicklungsumgebung wird beendet, ihre Daten bleiben erhalten.
if command -v aspire >/dev/null; then
  aspire stop --non-interactive >/dev/null 2>&1 || echo "Hinweis: Es lief keine Entwicklungsumgebung zum Beenden."
fi

step "Build"           dotnet build App.slnx
step "Tests"           dotnet test --solution App.slnx
step "Frontend-Tests"  npm run test:web
step "Frontend-Build"  npm run build:web
step "Betriebstests"   dotnet test --project Tests/Deployment
