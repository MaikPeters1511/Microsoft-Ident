# 0005 – Rollen und starke Anmeldung

Status: angenommen (2026-11-25)

## Kontext
Admin-Funktionen sind besonders schützenswert.

## Entscheidung
Es gibt die festen Rollen Benutzer und Administrator. Admin-Funktionen verlangen eine Anmeldung mit Passkey oder mit Passwort und zweitem Faktor. Der erste Administrator wird über `Admin:InitialEmail` bestimmt. Die administrative Sperre ist von der automatischen Sperre getrennt.

## Konsequenzen
- Die Policy prüft Rolle, Anmeldemethode und Aktualität serverseitig.
- Verliert der einzige Administrator alle Faktoren, lässt sich das nicht über die Oberfläche beheben.

## Ergänzung (2026-11-25, Umsetzung)
- **Rolle `User` implizit:** Gespeichert wird nur `Administrator`. So kann kein Konto ohne Grundrolle entstehen.
- **Prüfung aus der Datenbank:** Admin-Anfragen lesen Rolle und Sperre bei jeder Anfrage neu. Es gibt bewusst kein `AddRoles` und keine Rollen-Claims; `[Authorize(Roles = …)]` lässt niemanden durch.
- **Letzter Administrator:** Änderungen laufen unter `pg_advisory_xact_lock`; darin wird erneut geprüft, dass der Handelnde aktiver Administrator ist. Zusammen mit dem Verbot von Aktionen gegen sich selbst bleibt immer einer übrig. Ohne die Sperre entstand im Test ein Zustand ohne Administrator.
- **Administrative Sperre:** Eigenes Feld. Jede Passwort- oder Codeanmeldung prüft es mit dem Stand, den die Kontosperre geladen hat (spätere Änderungen sieht dieser nicht); zusätzlich beendet `SignInManager.ValidateSecurityStampAsync` Sitzungen gesperrter Konten, auch wenn deren Stamp aktuell ist.
- **Schutz der Anmeldeverfahren:** Besitzt ein Administrator einen Passkey oder 2FA, verlangen Änderungen daran eine starke Anmeldung. Sonst wäre er nur so gut geschützt wie sein Passwort. Nicht abgedeckt ist ein Administrator ganz ohne starken Faktor.
