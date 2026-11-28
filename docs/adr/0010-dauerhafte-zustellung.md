# 0010 – Dauerhafte Zustellung

Status: angenommen (2026-11-27)

## Kontext
Offene Nachrichten lagen im Arbeitsspeicher und gingen bei einem Neustart oder nach rund 20 Sekunden Mailausfall verloren. Gescheitertes stand nur im Log ([Spec](../../UserStories/specs/production-runtime.openspec.md)).

## Entscheidungen des Product Owners
- Persistenz von **Wolverine** (die frühere Entscheidung gegen eine Outbox ist aufgehoben).
- Alarme über einen **Prüfbefehl**, den der Betrieb selbst aufruft.

## Entscheidung
- **Nur `AccountMail` ist dauerhaft.**
- **Befund:** Sobald ein Datenbankspeicher eingerichtet ist, speichert Wolverine auch **nicht dauerhafte** Nachrichten, wenn sie endgültig scheitern. Im Versuch lag so eine Registrierung mit Passwort in der Tabelle, binär gespeichert (eine Textsuche übersieht das). Zwei unabhängige Schutzschichten: `DeliveryPolicy` **verwirft** jede andere Nachricht nach einem Fehler, auch künftige, und `[JsonIgnore]` schließt das Passwort von jeder gespeicherten Form aus. Direkte Aufrufe (`InvokeAsync`) werfen weiterhin und wurden nicht gespeichert.
- **Absicht statt Link:** Gespeichert werden Art, Konto, Empfänger, Sprache, Annahmezeitpunkt und bei Rollen-Nachrichten die Anmeldeverfahren. Token und Link entstehen beim Versand. Auf die Verschlüsselung von Wolverine verlassen wir uns nicht.
- **Fehlertexte** werden gespeichert. Die Anwendung wirft deshalb eigene Ausnahmen mit unbedenklichen Texten; Einzelheiten stehen als innere Ausnahme nur im Log.
- **Endgültig** ist nur die Ablehnung der Nachricht oder ihres Empfängers (5xx). Alles andere wird wiederholt: 10 s, 1, 5, 15, 30 min, dann stündlich, bis 24 Stunden seit der Annahme. Nach erfolgreichem Senden scheitert der Versand nie.
- **Eigener Annahmezeitpunkt:** Wolverine behält beim erneuten Zustellen den alten Zeitpunkt. `delivery-retry` setzt ihn neu (`EditAndReplayAsync`).
- **Schema `public`** statt eines eigenen: Dort reichen die Rechte aus Etappe 2; ein eigenes Schema hätte `app_owner` mehr Rechte oder eine geänderte Ersteinrichtung abverlangt.
- **Eine Instanz** (`DurabilityMode.Solo`): Offene Nachrichten werden nach einem Abbruch sofort übernommen.
- **Nachricht zur automatischen Sperre:** In der Anfrage nur vorgemerkt, danach gespeichert; sie entsteht nur für vorhandene Konten.

## Verworfen
Eigene Outbox-Tabelle; weiter ohne Speicherung; Webhook; Verwaltungsansicht; Nachrichten mit fertigem Link; Registrierung mit Passwort oder Hash speichern; Konfigurationsschalter zum Abschalten der Persistenz (Tests ohne Datenbank nutzen `DisableAllWolverineMessagePersistence()`).

## Konsequenzen
- Die API startet nicht mehr ohne erreichbare Datenbank; im Betrieb startet der Container neu.
- Nachricht und Änderung liegen **nicht** in einer Transaktion. Scheitert das Speichern, wirft Wolverine **nicht**: Es versucht es viermal, verwirft die Nachricht und protokolliert nur ihre Art. Die Änderung bleibt erfolgreich. **Der Prüfbefehl meldet eine so verlorene Nachricht nicht.**
- Doppelte Zustellung ist möglich, wenn die API zwischen Versand und Vermerk abbricht.
- Registrierungen und anonyme Anforderungen gehen bei einem Neustart verloren.
- Empfängeradressen stehen in der Datenbank, auch in Fehlereinträgen (bis 7 Tage). Die Sicherung (Etappe 4) muss das bedenken.
- Eine neue Nachrichtenart wird nach Fehlern verworfen. Soll sie dauerhaft sein, braucht sie eine Entscheidung; `OnlyAccountMail_IsDurable` fällt sonst auf.
- Zwei Unterpakete von Wolverine sind abgewandelte Fassungen (`Patched.DistributedLock.*`).

## Zeitmessung (lokal, 40 Runden, sperrender 5. Fehlversuch)
Kriterium vorab: Verhältnis der Mediane 0,9 bis 1,1 und „vorhanden langsamer“ in 35 bis 65 % der Runden.

| Variante | Verhältnis | vorhanden langsamer |
|---|---|---|
| mit Aufschieben | 1,009 | 58 % |
| ohne Aufschieben (Gegenprobe der Messung) | 1,010 | 55 % |

**Die Messung unterscheidet die Varianten nicht.** Sie zeigt nur, dass die gewählte Lösung unauffällig ist, nicht, dass das Aufschieben nötig war. Dass die Anfrage nicht auf das Speichern wartet, belegt der Test mit absichtlich langsamem Speicher. Neu zu messen auf der Zielumgebung unter Last.
