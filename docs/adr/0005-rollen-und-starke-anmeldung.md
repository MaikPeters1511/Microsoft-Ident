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
- **Administrative Sperre:** Eigenes Feld. Jede Passwort- oder Codeanmeldung prüft es mit dem Stand, den die Kontosperre geladen hat; eine Sitzung beginnt nur, wenn dessen Security Stamp dann noch gilt (Stufe 9), und Entsperren ändert den Stamp; zusätzlich beendet `SignInManager.ValidateSecurityStampAsync` Sitzungen gesperrter Konten, auch wenn deren Stamp aktuell ist.
- **Schutz der Anmeldeverfahren:** Besitzt ein Administrator einen Passkey oder 2FA, verlangen Änderungen daran eine starke Anmeldung. Sonst wäre er nur so gut geschützt wie sein Passwort. Nicht abgedeckt ist ein Administrator ganz ohne starken Faktor (geschlossen durch die Ergänzung vom 2026-11-26).

## Ergänzung (2026-11-26, Review M3)
- **Nur mit zweitem Faktor:** Die Rolle wird nur an Konten mit Passkey oder 2FA vergeben. Ein Administrator kann den letzten Faktor nicht entfernen, und die 2FA eines Administrators ohne Passkey wird nicht zurückgesetzt (erst die Rolle entziehen).
- **Dieselbe Kontosperre:** Beförderung, Löschen eines Passkeys und Deaktivieren der 2FA prüfen und ändern unter derselben Zeilensperre. Ohne sie verloren im Test bei gleichzeitigen Anfragen Administratoren beide Faktoren.
- **Beförderung beendet Sitzungen** (neuer Security Stamp). Die Nachricht nennt Anzahl und Daten der Passkeys und den 2FA-Stand, aber keine frei wählbaren Namen.
- **Erster Administrator nur beim Start,** nicht mehr bei Bestätigung oder Passwort-Reset. So liegt zwischen Einrichtung und Rollenvergabe ein bewusster Schritt, vor dem die Faktoren geprüft werden können.
- **Restrisiko:** Ein vorher untergeschobener Faktor wird nicht erkannt. Wer ihn besitzt, kann sich nach der Beförderung neu damit anmelden und gilt als stark angemeldet, bis der Faktor entfernt ist. Die Nachricht macht ihn nur sichtbar.

## Ergänzung (2026-11-26, Stufe 9)
- Auch der **erste Administrator** bekommt eine Nachricht mit seinen Anmeldeverfahren.
- **Fremder Faktor ohne eigenen:** Die betroffene Person kann ihn nicht selbst entfernen (Änderungen verlangen eine starke Anmeldung). Eine andere Person mit Administratorrolle sperrt das Konto oder entzieht die Rolle; beim ersten Administrator greift der Betrieb in die Datenbank ein (README).
