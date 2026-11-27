#!/bin/sh
set -eu
# Interne Zertifizierungsstelle zusätzlich zu den Systemzertifikaten vertrauen (etwa für den Mailserver).
if [ -s /run/ca/ca.crt ]; then
  cat /etc/ssl/certs/ca-certificates.crt /run/ca/ca.crt > /tmp/ca-bundle.crt
  export SSL_CERT_FILE=/tmp/ca-bundle.crt
fi
exec dotnet /app/Api.dll "$@"
