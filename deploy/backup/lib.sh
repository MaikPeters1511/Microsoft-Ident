# Gemeinsam für Sicherung, Prüfung und Wiederherstellung. Wird mit "source" geladen.
NAME_PATTERN='^app-backup-[0-9]{8}T[0-9]{6}Z$'
FILES=(db.dump.gpg keys.tar.gpg)
ALL_FILES=(db.dump.gpg keys.tar.gpg manifest manifest.sig)

fail() { printf '%s\n' "$*"; exit 1; }

# Meldungen von GnuPG können Kennungen enthalten; die Skripte geben eigene Meldungen aus.
gpgq() { gpg --batch --quiet --no-tty --no-auto-key-retrieve "$@" 2>/dev/null; }

use_keyring() { GNUPGHOME=$(mktemp -d /tmp/gnupg.XXXXXX) && export GNUPGHOME; }

epoch() { date -u -d "${1:0:4}-${1:4:2}-${1:6:2} ${1:9:2}:${1:11:2}:${1:13:2}" +%s; }

manifest_text() { # ordner name created
  local file sum size
  printf 'format=1\nname=%s\ncreated=%s\n' "$2" "$3"
  for file in "${FILES[@]}"; do
    sum=$(sha256sum "$1/$file") || return 1
    size=$(stat -c %s "$1/$file") || return 1
    printf '%s %s %s\n' "$file" "${sum%% *}" "$size"
  done
}

# Genau die vier Dateien, nichts sonst, keine Verknüpfungen.
has_layout() { # ordner
  local file
  [ -d "$1" ] && [ ! -L "$1" ] || return 1
  for file in "${ALL_FILES[@]}"; do [ -f "$1/$file" ] && [ ! -L "$1/$file" ] || return 1; done
  [ "$(find "$1" -mindepth 1 -maxdepth 1 | wc -l)" -eq ${#ALL_FILES[@]} ]
}

# 0 gültig (setzt CREATED), 1 ungültig (setzt REASON), 2 nicht prüfbar. "name" ist der erwartete Ordnername.
verify_backup() { # ordner name vertrauter-schlüssel
  local status
  REASON=""
  CREATED=""
  [[ $2 =~ $NAME_PATTERN ]] || { REASON="kein Name einer Sicherung"; return 1; }
  has_layout "$1" || { REASON="unvollständig oder mit fremden Dateien"; return 1; }
  # Der Schlüsselbund enthält nur die vom Betrieb angegebenen Schlüssel: Nur ihre Signaturen sind gültig.
  use_keyring || return 2
  gpgq --import "$3" || { REASON="der vertraute Schlüssel zum Prüfen ist unbrauchbar"; return 2; }
  status=$(gpg --batch --quiet --no-tty --no-auto-key-retrieve --status-fd 1 \
    --verify "$1/manifest.sig" "$1/manifest" 2>/dev/null) || { REASON="Signatur ungültig oder fremd"; return 1; }
  grep -q '^\[GNUPG:\] VALIDSIG ' <<<"$status" || { REASON="Signatur ungültig oder fremd"; return 1; }
  if grep -qE '^\[GNUPG:\] (EXPKEYSIG|REVKEYSIG|BADSIG|ERRSIG) ' <<<"$status"; then
    REASON="Signatur ungültig oder fremd"
    return 1
  fi
  CREATED=$(sed -n 's/^created=//p' "$1/manifest")
  [ "app-backup-$CREATED" = "$2" ] || { REASON="Zeitpunkt passt nicht zum Namen"; return 1; }
  cmp -s "$1/manifest" <(manifest_text "$1" "$2" "$CREATED") || { REASON="Inhalt verändert oder abgeschnitten"; return 1; }
}

# Rest eines abgebrochenen Laufs: höchstens die bekannten Dateien, sonst bleibt er unangetastet.
only_known_files() { # ordner
  local entry base
  for entry in "$1"/* "$1"/.[!.]*; do
    [ -e "$entry" ] || [ -L "$entry" ] || continue
    base=${entry##*/}
    case " ${ALL_FILES[*]} " in *" $base "*) ;; *) return 1 ;; esac
    [ -f "$entry" ] && [ ! -L "$entry" ] || return 1
  done
}

is_own_backup() { # ordner name
  has_layout "$1" || return 1
  [ "$(sed -n '1,3p' "$1/manifest")" = "$(printf 'format=1\nname=%s\ncreated=%s' "$2" "${2#app-backup-}")" ]
}

# Nie rekursiv: nur die bekannten Dateien, dann den leeren Ordner.
delete_backup() { # ordner
  local file
  for file in "${ALL_FILES[@]}"; do rm -f -- "$1/$file"; done
  rmdir -- "$1"
}
