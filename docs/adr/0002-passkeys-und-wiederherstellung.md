# 0002 – Passkeys und Wiederherstellung

Status: angenommen (2026-11-25)

## Kontext
Passkeys sind an die Relying-Party-ID gebunden, und Geräte gehen verloren.

## Entscheidung
`ServerDomain` kommt aus der Konfiguration (lokal `localhost`). User Verification und Resident Key sind `required`. Das Passwort bleibt Pflicht. Die Wiederherstellung per E-Mail ändert weder Passkeys noch 2FA. Die Anmeldung mit Passkey ersetzt den zweiten Faktor.

## Konsequenzen
- Ein Domainwechsel macht vorhandene Passkeys unbrauchbar.
- Attestation wird nicht geprüft.
- Die Sicherheit eines Kontos hängt auch am E-Mail-Postfach.
