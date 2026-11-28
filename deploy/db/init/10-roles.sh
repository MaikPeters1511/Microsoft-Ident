#!/usr/bin/env bash
set -euo pipefail
psql -v ON_ERROR_STOP=1 -U "$POSTGRES_USER" -d "$POSTGRES_DB" \
  -v owner="$(cat /run/secrets/db_owner_password)" -v api="$(cat /run/secrets/db_api_password)" \
  -v backup="$(cat /run/secrets/db_backup_password)" <<'SQL'
CREATE ROLE app_owner LOGIN PASSWORD :'owner';
CREATE ROLE app_api LOGIN PASSWORD :'api';
-- Nur lesen; die Rechte an den Tabellen vergibt der Schemaschritt.
CREATE ROLE app_backup LOGIN PASSWORD :'backup';
REVOKE ALL ON DATABASE appdb FROM PUBLIC;
GRANT CONNECT ON DATABASE appdb TO app_owner, app_api, app_backup;
ALTER SCHEMA public OWNER TO app_owner;
GRANT USAGE ON SCHEMA public TO app_api;
SQL
