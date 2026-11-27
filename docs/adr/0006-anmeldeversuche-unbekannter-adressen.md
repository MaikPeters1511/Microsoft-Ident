# 0006 – Anmeldeversuche für unbekannte Adressen zählen

Status: angenommen (2026-11-26)

## Kontext
Bei vorhandenen Konten laufen die ersten fünf Passwortprüfungen nacheinander unter einer Zeilensperre, danach ist das Konto gesperrt. Unbekannte Adressen berechneten nur einen Ersatz-Hash. An der Dauer ließ sich erkennen, ob es ein Konto gibt (Review L2). Ein erster Versuch, alle Anfragen für eine unbekannte Adresse einzureihen, drehte den Unterschied nur um.

## Entscheidung
Unbekannte Adressen durchlaufen dieselbe Folge: sperren, „gesperrt?“, Hash unter der Sperre, zählen, nach fünf Fehlversuchen 15 Minuten gesperrt und Hash außerhalb der Sperre. Die Zählregel ist `FailureState` in der Domain, die Grenzen stammen aus `IdentityOptions.Lockout`.
- **PostgreSQL statt Arbeitsspeicher:** ähnliche Datenbankschritte, gilt über Neustarts und Instanzen, lässt sich nicht durch Fluten verdrängen.
- **Nur ein Hash der Adresse** (SHA-256 der Großschreibung). Das ist ein Pseudonym: Eine vermutete Adresse lässt sich nachrechnen.
- **24 Stunden** seit dem letzten Versuch, Aufräumen im Hintergrund (nach 1 Minute, dann stündlich). Nicht beim Anmelden: Das kostete nur unbekannte Adressen Zeit.
- Keine Antwortänderung, keine Nachricht.

## Konsequenzen
- Die Anwendung speichert pseudonyme Daten zu Adressen ohne Konto. Das gehört in eine Datenschutzbeschreibung.
- Wachstum: je Adresse eine Zeile, je Quelle durch das Rate Limit höchstens 28 800 neue Zeilen in 24 Stunden. Bei vielen Quellen entsprechend mehr.
- **Rest:** Bei vielen gleichzeitigen Versuchen auf ein entsperrtes Konto bleibt ein kleiner messbarer Unterschied (Review, L2).
- **Rest:** Fehlversuche bei Konten verfallen nicht, die für unbekannte Adressen nach 24 Stunden. Wer vier Versuche macht, länger wartet und dann misst, kann den Unterschied wieder sehen. Das wurde nicht gemessen, sondern folgt aus dem Entwurf.

## Ergänzung (2026-11-26, Stufe 12): festes Zeitfenster
- **Ursache des Rests:** überwiegend ein zusätzlicher Datenbankbefehl je gezähltem Fehlversuch bei Konten (Identity prüft beim Speichern die Eindeutigkeit). Die zuerst vermutete Sperr-Nachricht war es nicht.
- **Entscheidung:** Jeder gezählte Fehlversuch hält die Sperre mindestens 100 ms (`AttemptSlot`), für Konten und unbekannte Adressen, auch bei zweitem Faktor, Passwortänderung und Bestätigung. Nicht konfigurierbar; ein API-Test prüft den Wert.
- **Verworfen:** Befehle nachahmen (bricht unbemerkt bei Identity-Updates) und Identity beim Zählen ersetzen.
- **Folgen:** langsamere Fehlversuche, längere Sperrdauer in der Datenbank. Erfolgreiche Anmeldungen warten nicht. Wirkt nur, solange die Arbeit unter 100 ms bleibt. Bei gleichzeitigen Versuchen bleibt ein kleinerer Rest (Review, L2).

## Ergänzung (2026-11-27, Stufe 15): Fenster auch bei Erfolg
- **Anlass:** Befund M4. Kurze gelungene Prüfungen verrieten bei abgelehnten Konten das richtige Passwort und über Registrieren und Anmelden, ob eine Adresse vergeben war.
- **Entscheidung:** `AttemptSlot` wird nach jeder Prüfung gefüllt, gelungen oder nicht. Das ersetzt die Folge „erfolgreiche Anmeldungen warten nicht“ aus Stufe 12.
- **Verworfen:** nur abgelehnte Antworten auf eine Gesamtdauer auffüllen (zweite Stelle mit Zeitlogik; gleichzeitige Anfragen blieben unterschiedlich).
- **Folgen:** erfolgreiche Anmeldungen dauern lokal etwa 70 ms länger; gleichzeitige Anmeldungen desselben Kontos laufen nacheinander. Messung im Review-Bericht (M4).
