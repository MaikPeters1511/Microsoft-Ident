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

## Ergänzung zur Umsetzung (2026-11-25)
- Jede Passkey-Challenge wird serverseitig genau einmal eingelöst (Tabelle `UsedPasskeyChallenges`), weil Identity den Vorgang nur im Cookie hält.
- Anmeldung über `PerformPasskeyAssertionAsync` mit eigener Prüfung des Kontostatus; `PasskeySignInAsync` wird nicht verwendet.
- Erlaubt ist ausschließlich die Origin aus `App:PublicUrl`.

## Ergänzung nach dem Security-Review (2026-11-25)
- Die Bestätigung verlangt Link **und** Passwort. Sonst könnte jemand ein Konto auf eine fremde Adresse anlegen, das der Inhaber mit einem Klick freischaltet.
- Die Wiederherstellung gilt auch für unbestätigte Konten und bestätigt sie. So holt der Inhaber des Postfachs eine vorab belegte Adresse zurück.
- Folge für Passkeys und 2FA: Beide dürfen nur an bestätigten Konten eingerichtet werden.
