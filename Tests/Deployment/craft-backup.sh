#!/usr/bin/env bash
# Nur für Tests: benennt eine Sicherung auf einen anderen Zeitpunkt um und signiert sie neu.
#   craft-backup.sh <vorhandener Name> <neuer Zeitpunkt> <privater Signierschlüssel|-> [kaputte Datenbank]
set -euo pipefail
source /opt/backup/lib.sh
source_name=$1 created=$2 key=$3 broken=${4:-}
name="app-backup-$created"
mkdir "/backup/$name"
for file in "${FILES[@]}"; do cp "/backup/$source_name/$file" "/backup/$name/$file"; done
use_keyring
if [ -n "$broken" ]; then
  rm "/backup/$name/db.dump.gpg"
  echo "kein Datenbankabzug" | gpg -q --batch --trust-model always --recipient-file /craft/enc.pub --encrypt >"/backup/$name/db.dump.gpg"
fi
manifest_text "/backup/$name" "$name" "$created" >"/backup/$name/manifest"
if [ "$key" != "-" ]; then
  gpg -q --batch --import "/craft/$key"
  gpg -q --batch --detach-sign --output "/backup/$name/manifest.sig" "/backup/$name/manifest"
fi
chmod 755 "/backup/$name"; chmod 644 "/backup/$name"/*
