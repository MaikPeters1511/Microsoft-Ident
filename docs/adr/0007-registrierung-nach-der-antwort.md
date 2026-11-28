# 0007 – Registrierung nach der Antwort verarbeiten

Status: angenommen (2026-11-26)

## Kontext
Bei einer freien Adresse legte die Registrierung vor der Antwort Konto und Bestätigungstoken an, bei einer vergebenen berechnete sie nur einen Ersatz-Hash. Der Unterschied war messbar (Review L6).

## Entscheidung
Die Anfrage prüft nur die Eingaben und stellt `CompleteRegistration` in die lokale Wolverine-Warteschlange. Nachschlagen, Anlegen und Nachricht folgen nach der Antwort. Verworfen wurden eine feste Mindestdauer (versagt unter Last) und das Nachahmen der Datenbankschritte (bei L2 blieb trotzdem ein Rest). Der Ersatz-Hash für vergebene Adressen bleibt, damit auch die Arbeit im Hintergrund ähnlich schwer ist.

## Konsequenzen
- Die Antwortzeit hängt nicht mehr vom Kontobestand ab.
- **Scheitert die Verarbeitung,** hat die Person trotzdem „angenommen“ gesehen. Der Fehler steht nur im Log (Fehlerqueue im Arbeitsspeicher); sie muss sich erneut registrieren. Probe mit angehaltener Datenbank: 202, danach „moved to the error queue“, ohne Adresse und Passwort im Log.
- **Neustart:** Noch nicht verarbeitete Registrierungen gehen verloren. Das Passwort wird nirgends gespeichert.
- Unmittelbar nach der Antwort kann das Konto noch fehlen. Eine sofortige Anmeldung wird wie bei jeder unbestätigten oder unbekannten Adresse abgelehnt.
- Die Nachricht enthält ein Passwort; wie alle Nachrichten überschreibt sie `ToString()` (`MessageLoggingTests`).
- **Ergänzung (2026-11-27, [ADR 0010](0010-dauerhafte-zustellung.md)):** Seit es einen Datenbankspeicher für die Zustellung gibt, wird eine gescheiterte Registrierung ausdrücklich verworfen, und das Passwort ist von jeder gespeicherten Form ausgeschlossen. Der Betrieb erfährt über `delivery-check` davon.
