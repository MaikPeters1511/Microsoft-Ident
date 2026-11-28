# Protokolle sichern und prüfen. Wird von deploy/ops.sh geladen und läuft auf dem Server, nicht im Container.
# Muss mit Bash 3.2 (macOS) und ohne GNU-Werkzeuge laufen.
LOG_SERVICES=(db migrate api web)
LOG_PATTERN='^app-logs-[0-9]{8}T[0-9]{6}Z-([0-9]{1,12})-[0-9]+\.log$'
# Docker kann eine Zeile erst kurz nach ihrem Zeitstempel ausliefern; die Überschneidung ergibt höchstens Doppelte.
LOG_OVERLAP=60

say() { printf '%s\n' "$*"; }

# Wert aus Umgebung oder Env-Datei, so wie Compose ihn sieht. 1: nicht gesetzt, 2: nicht ermittelbar.
setting() {
  local all line
  all=$(dc config --environment 2>/dev/null) || return 2
  line=$(grep -m1 "^$1=" <<<"$all") || return 1
  printf '%s' "${line#*=}"
}

log_folder() { # setzt LOGS
  LOGS=$(setting LOG_DIR)
  if [ $? -eq 2 ]; then say "Die Compose-Einstellungen sind nicht lesbar."; return 1; fi
  case $LOGS in /*) ;; *) say "LOG_DIR fehlt oder ist kein absoluter Pfad."; return 1 ;; esac
  [ -d "$LOGS" ] || { say "LOG_DIR ist kein vorhandener Ordner."; return 1; }
}

last_success() { # ordner; gibt die Unixzeit des letzten erfolgreichen Laufs aus
  local value
  [ -f "$1/.app-logs-state" ] || return 1
  value=$(sed -n 's/^last=\([0-9]\{1,12\}\)$/\1/p' "$1/.app-logs-state")
  [ -n "$value" ] || return 1
  printf '%s' "$value"
}

# In einer Unter-Shell: umask und trap gelten nur hier.
logs_export() (
  days=$(setting LOG_RETENTION_DAYS)
  case $? in 0) ;; 1) days=14 ;; *) say "Die Compose-Einstellungen sind nicht lesbar."; exit 1 ;; esac
  [[ $days =~ ^[1-9][0-9]{0,3}$ ]] || { say "LOG_RETENTION_DAYS muss eine ganze Zahl von 1 bis 9999 sein."; exit 1; }
  log_folder || exit 1
  # Nur das ausführende Konto darf lesen, auch während die Datei entsteht.
  umask 077
  now=$(date +%s)
  name="app-logs-$(date -u +%Y%m%dT%H%M%SZ)-$now-$$.log"
  partial="$LOGS/.partial-$name"
  state="$LOGS/.app-logs-state"
  trap 'rm -f -- "$partial" "$state.$$"' EXIT
  : >"$partial" 2>/dev/null || { say "LOG_DIR ist nicht beschreibbar."; exit 1; }

  since=()
  if last=$(last_success "$LOGS"); then since=(--since "$((last - LOG_OVERLAP))"); fi
  # Über "cat", damit auch ein Schreibfehler (volle Platte) den Lauf scheitern lässt.
  dc logs --no-color --timestamps ${since[@]+"${since[@]}"} "${LOG_SERVICES[@]}" 2>/dev/null | cat >"$partial"
  result="${PIPESTATUS[*]}"
  [ "$result" = "0 0" ] || { say "Die Protokolle ließen sich nicht vollständig lesen und schreiben (Docker und Speicherplatz prüfen)."; exit 1; }
  lines=$(wc -l <"$partial" | tr -d ' ')
  mv -- "$partial" "$LOGS/$name" || { say "Die Datei ließ sich nicht ablegen."; exit 1; }
  # Erst jetzt gilt der Lauf: Der Stand ist seine Startzeit.
  printf 'format=1\nlast=%s\n' "$now" >"$state.$$" && mv -- "$state.$$" "$state" \
    || { say "Der Stand ließ sich nicht speichern; der nächste Lauf liest die Zeilen erneut."; exit 1; }
  say "Protokolle gesichert: $name ($lines Zeilen)."

  # Erst nach dem erfolgreichen Lauf, und nur Dateien mit dem eigenen Namensmuster.
  failed=0
  shopt -s nullglob
  for path in "$LOGS"/app-logs-*.log "$LOGS"/.partial-app-logs-*.log; do
    base=${path##*/}
    [[ ${base#.partial-} =~ $LOG_PATTERN ]] || continue
    created=${BASH_REMATCH[1]}
    [ "$base" != "$name" ] && [ -f "$path" ] && [ ! -L "$path" ] || continue
    [ $((now - created)) -gt $((days * 86400)) ] || continue
    rm -f -- "$path" || { say "Konnte nicht gelöscht werden: $base"; failed=1; }
  done
  exit "$failed"
)

# 0 aktuell gesichert, 1 überfällig oder nie, 2 nicht prüfbar.
logs_check() (
  max_age=7200
  clock_skew=300
  log_folder || exit 2
  [ -r "$LOGS" ] && [ -x "$LOGS" ] || { say "LOG_DIR ist nicht lesbar."; exit 2; }
  if [ -e "$LOGS/.app-logs-state" ] && [ ! -r "$LOGS/.app-logs-state" ]; then say "Der Stand ist nicht lesbar."; exit 2; fi
  last=$(last_success "$LOGS") || { say "Es gibt noch keine erfolgreiche Sicherung der Protokolle."; exit 1; }
  age=$(($(date +%s) - last))
  if [ "$age" -lt $((-clock_skew)) ]; then say "Der Stand liegt in der Zukunft; Uhr und Ordner prüfen."; exit 1; fi
  if [ "$age" -gt "$max_age" ]; then say "Die Sicherung der Protokolle ist überfällig (vor $((age / 60)) Minuten, erlaubt 120)."; exit 1; fi
  say "Protokolle zuletzt vor $((age / 60)) Minuten gesichert."
)
