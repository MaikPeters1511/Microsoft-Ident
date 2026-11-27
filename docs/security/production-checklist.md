# Vor einem Produktivbetrieb

Ein Produktions-Deployment ist nicht Teil der Spec. Ohne diese Punkte ist die Anwendung nicht dafür bereit.

- **Data-Protection-Schlüssel:** `DataProtection:KeysPath` ist außerhalb von Development Pflicht. Das Verzeichnis muss dauerhaft, für alle Instanzen gemeinsam, gesichert und zugriffsgeschützt sein (sonst sind 2FA-Schlüssel nach einem Verlust unbrauchbar). **Offen:** Die Schlüsseldateien liegen unverschlüsselt; Verschlüsselung per Zertifikat oder Schlüsselspeicher ergänzen.
- **ForwardedHeaders** mit bekannten Proxies; sonst teilen sich alle Besucher ein Rate Limit. Das Limit gilt je Instanz.
- **Host der Oberfläche:** Content-Security-Policy, HSTS, `X-Content-Type-Options`, `Referrer-Policy`, `frame-ancestors`.
- **`App:PublicUrl` und `Passkeys:ServerDomain`** auf die echte Domain setzen. Eine spätere Änderung der Domain macht Passkeys unbrauchbar.
- **Mail:** echter Versand über TLS mit Anmeldedaten aus einem Secret Store; dauerhafte Zustellung (Outbox).
- **Datenbank:** Migrationen im Deployment ausführen, Verbindung verschlüsseln, Sicherungen.
- **Administration:** Bei der Ersteinrichtung vor dem Neustart die Faktoren des konfigurierten Kontos prüfen, danach `Admin:InitialEmail` entfernen, mindestens zwei Administratoren. Vor jeder Beförderung klären, wem die vorhandenen Faktoren gehören (Restrisiko zu M3). Bestehende Administratoren ohne zweiten Faktor aus früheren Ständen bereinigen. Für den Fall, dass der erste Administrator nur einen fremden Faktor hat, den Notfallweg aus der README (Rolle in der Datenbank löschen) einplanen. Das Admin-Protokoll gegen Änderungen durch Datenbankzugriff absichern.
- **Logs und Telemetrie:** Zugriffsschutz und Aufbewahrungsdauer festlegen.
- **Bootstrap 6** ist eine Alpha-Version (ADR 0004).
- **`AllowedHosts`** auf die echten Hostnamen setzen. Ohne Wert oder mit `*` startet die Anwendung außerhalb von Development nicht; die Vorgabe `localhost` lehnt alle anderen Namen ab.
- **Mail:** Endgültig gescheiterte Zustellungen alarmieren (Log „moved to the error queue“). Offene Nachrichten überstehen keinen Neustart.
- **Grenzen je Instanz:** Mailgrenze und Rate Limit zählen je API-Instanz.
- **Zeitunterschiede (Review L2, L6):** Bei gleichzeitigen Anmeldeversuchen bleibt ein kleiner Rest. Auf der Zielumgebung neu messen, **auch unter Last**: Das Zeitfenster von 100 ms wirkt nur, solange eine Prüfung dort kürzer arbeitet (lokal bei Fehlversuchen bis 40 ms; gelungene Prüfungen nicht einzeln gemessen). Dabei auch **M4** nachmessen: registrieren und dann anmelden (Adresse vergeben gegen frei) sowie falsches gegen richtiges Passwort bei unbestätigtem und gesperrtem Konto.
- **Gescheiterte Registrierungen alarmieren:** Sie werden erst nach der Antwort verarbeitet; ein Fehler steht nur im Log („moved to the error queue“, ADR 0007).
- **Datenschutz:** Für Adressen ohne Konto werden 24 Stunden lang pseudonyme Zählstände gespeichert (`UnknownSignIns`, ADR 0006).
- **Manuelle Prüfungen** aus [manual-tests.md](../manual-tests.md) durchführen.
- Offene Befunde aus [review-2026-11.md](review-2026-11.md) entscheiden.
