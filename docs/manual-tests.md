# Manuelle Prüfungen

Die automatischen Tests nutzen einen virtuellen Authenticator, berechnete App-Codes und axe. Sie ersetzen keine Prüfung mit echten Geräten, einer Authenticator-App und einem Screenreader. Diese Punkte führt eine Person aus.

**Vorbereitung:** `aspire run`, dann <https://localhost:4200>. Nur Testkonten mit erfundenen Adressen und eigens dafür gewählten Passwörtern verwenden. Nachrichten stehen in Mailpit (Dashboard → `mailpit`). Durch anonyme Anfragen ausgelöste Nachrichten sind auf 3 je Art und Adresse in 15 Minuten begrenzt.

**Ergebnis eintragen:** `ok`, `Fehler: …` oder `nicht möglich: …`, dazu Datum, Browser und Version.

## Passkeys
| Nr. | Schritte | Erwartet | Ergebnis |
|---|---|---|---|
| P1 | Chrome: anmelden, Profil → „Passkey hinzufügen“, mit Touch ID bestätigen, abmelden, „Mit Passkey anmelden“ | Passkey erscheint in der Liste, Anmeldung ohne Passwort, Nachricht „Neuer Passkey“ | |
| P2 | Wie P1 in Safari | wie P1 | |
| P3 | Auf der Anmeldeseite das E-Mail-Feld anklicken | Der Passkey wird als Vorschlag angeboten (falls der Browser das unterstützt) | |
| P4 | Passkey auf Sicherheitsschlüssel oder Telefon anlegen und damit anmelden (falls der Browser das für `localhost` anbietet) | wie P1 | |
| P5 | Anlegen am Gerät abbrechen | verständliche Meldung, neuer Versuch möglich | |
| P6 | Passkey im Profil löschen, dann mit dem noch auf dem Gerät vorhandenen Passkey anmelden | keine Anmeldung, verständliche Meldung | |

## Authenticator-App
| Nr. | Schritte | Erwartet | Ergebnis |
|---|---|---|---|
| A1 | Profil → „2FA einrichten“, QR-Code mit der App scannen, Code eingeben | 2FA aktiv, 10 Wiederherstellungscodes | |
| A2 | Statt des QR-Codes den angezeigten Schlüssel in der App eintippen | App liefert gültige Codes | |
| A3 | Abmelden, mit Passwort und App-Code anmelden | Anmeldung gelingt | |
| A4 | Denselben Code innerhalb seiner Laufzeit erneut verwenden | abgelehnt | |
| A5 | Mit einem Wiederherstellungscode anmelden | gelingt genau einmal | |

## VoiceOver (macOS, mit Safari; ein/aus: Cmd+F5)
Je Seite: Wird der Seitentitel angesagt? Haben alle Felder und Knöpfe verständliche Namen? Werden Fehler und Erfolgsmeldungen vorgelesen? Ist die Reihenfolge sinnvoll, alles per Tastatur erreichbar und der Fokus nach Aktionen nicht verloren?

| Nr. | Ablauf | Ergebnis |
|---|---|---|
| V1 | Registrieren, auch mit ungültigen Eingaben, und E-Mail bestätigen | |
| V2 | Anmelden mit Passwort, zweitem Faktor und Passkey; falsches Passwort | |
| V3 | Passwort vergessen und zurücksetzen | |
| V4 | Profil: Name, Passwort, Passkeys (umbenennen, löschen mit Dialog), 2FA (QR-Code, Wiederherstellungscodes) | |
| V5 | Sprache und Darstellung umschalten, auf „Einstellungen“ ein Theme wählen | |
| V6 | Benutzerverwaltung: suchen, blättern, Konto öffnen, Aktion mit Dialog, Hinweise und Fehlermeldungen | |

## Nordlicht (Anmelden und Registrieren)
Auf einem echten Handy sowie in Safari und Firefox am Rechner, je in Hell und Dunkel.

| Nr. | Ablauf | Ergebnis |
|---|---|---|
| N1 | Anmeldeseite öffnen: sieht das Nordlicht gut aus, bewegt es sich flüssig, kommt es nach etwa 5 Sekunden zur Ruhe, keine Klötzchen oder Farbstufen? | |
| N2 | „Bewegung reduzieren“ einschalten: nur ein Standbild | |
| N3 | Während und nach der Bewegung tippen und anmelden: nichts ruckelt, Gerät wird nicht warm | |
| N4 | Handy drehen und Bildschirmtastatur öffnen: Bild passt sich an, ohne neu zu starten | |

