#!/bin/sh
# Exportiert das vertrauenswürdige .NET-Entwicklungszertifikat für den Angular-Dev-Server.
# Der private Schlüssel liegt unverschlüsselt in .certs/ (von Git ignoriert).
set -eu
cd "$(dirname "$0")/.."
umask 077
mkdir -p .certs
dotnet dev-certs https --export-path .certs/localhost.pem --format Pem --no-password
chmod 600 .certs/localhost.key
