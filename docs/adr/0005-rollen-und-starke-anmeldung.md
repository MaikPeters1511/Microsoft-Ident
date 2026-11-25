# 0005 – Rollen und starke Anmeldung

Status: angenommen (2026-11-25)

## Kontext
Admin-Funktionen sind besonders schützenswert.

## Entscheidung
Es gibt die festen Rollen Benutzer und Administrator. Admin-Funktionen verlangen eine Anmeldung mit Passkey oder mit Passwort und zweitem Faktor. Der erste Administrator wird über `Admin:InitialEmail` bestimmt. Die administrative Sperre ist von der automatischen Sperre getrennt.

## Konsequenzen
- Die Policy prüft Rolle, Anmeldemethode und Aktualität serverseitig.
- Verliert der einzige Administrator alle Faktoren, lässt sich das nicht über die Oberfläche beheben.
