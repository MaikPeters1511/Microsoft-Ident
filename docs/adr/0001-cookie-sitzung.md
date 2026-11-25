# 0001 – Cookie-Sitzung

Status: angenommen (2026-11-25)

## Kontext
Die Angular-App wird unter derselben Origin wie die API ausgeliefert. Tokens im Browser-Speicher sind bei XSS auslesbar.

## Entscheidung
Die Sitzung ist das ASP.NET-Core-Identity-Cookie: HttpOnly, Secure, SameSite=Strict, 8 Stunden gleitend. Kein JWT.

## Ergänzung (2026-11-25)
Anmeldemethode und -zeit liegen in den `AuthenticationProperties` der Sitzung. Eigene Claims gehen bei der Prüfung des Security Stamps verloren. Zwischen Passwort und zweitem Faktor gibt es nur ein 5-Minuten-Cookie ohne Zugriffsrechte.

## Konsequenzen
- Alle zustandsändernden Requests brauchen Antiforgery-Schutz.
- Lokal ist ein Dev-Proxy nötig, produktiv ein Reverse Proxy.
- Clients außerhalb des Browsers brauchen ein eigenes ADR.
- Abmelden löscht das Cookie im Browser. Eine zuvor kopierte Sitzung bleibt bis zum Ablauf gültig; alle Sitzungen enden nur über den Security Stamp (z.B. Passwort zurücksetzen).
