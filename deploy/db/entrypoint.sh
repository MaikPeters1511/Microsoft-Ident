#!/usr/bin/env bash
set -euo pipefail
# PostgreSQL verlangt, dass nur sein Benutzer den Schlüssel lesen kann. Die bereitgestellte Datei erfüllt das nicht.
install -m 0600 /run/secrets/db.key /tmp/db.key
# Knappe Fehlermeldungen: Die Zeile DETAIL nennt Datenwerte, etwa eine doppelte E-Mail-Adresse. Nicht einstellbar.
exec docker-entrypoint.sh postgres \
  -c ssl=on -c ssl_min_protocol_version=TLSv1.2 \
  -c ssl_cert_file=/run/secrets/db.crt -c ssl_key_file=/tmp/db.key \
  -c log_error_verbosity=terse \
  -c hba_file=/etc/app/pg_hba.conf
