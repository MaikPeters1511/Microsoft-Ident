# Vor einem Produktivbetrieb

Ein Produktions-Deployment ist nicht Teil der Spec. Ohne diese Punkte ist die Anwendung nicht dafür bereit.

- **Data-Protection-Schlüssel** gesichert und für alle Instanzen gemeinsam ablegen (sonst sind 2FA-Schlüssel nach einem Verlust unbrauchbar).
- **ForwardedHeaders** mit bekannten Proxies; sonst teilen sich alle Besucher ein Rate Limit. Das Limit gilt je Instanz.
- **Host der Oberfläche:** Content-Security-Policy, HSTS, `X-Content-Type-Options`, `Referrer-Policy`, `frame-ancestors`.
- **`App:PublicUrl` und `Passkeys:ServerDomain`** auf die echte Domain setzen. Eine spätere Änderung der Domain macht Passkeys unbrauchbar.
- **Mail:** echter Versand über TLS mit Anmeldedaten aus einem Secret Store; dauerhafte Zustellung (Outbox).
- **Datenbank:** Migrationen im Deployment ausführen, Verbindung verschlüsseln, Sicherungen.
- **Administration:** Bei der Ersteinrichtung vor dem Neustart die Faktoren des konfigurierten Kontos prüfen, danach `Admin:InitialEmail` entfernen, mindestens zwei Administratoren. Vor jeder Beförderung klären, wem die vorhandenen Faktoren gehören (Restrisiko zu M3). Bestehende Administratoren ohne zweiten Faktor aus früheren Ständen bereinigen. Für den Fall, dass der erste Administrator nur einen fremden Faktor hat, den Notfallweg aus der README (Rolle in der Datenbank löschen) einplanen. Das Admin-Protokoll gegen Änderungen durch Datenbankzugriff absichern.
- **Logs und Telemetrie:** Zugriffsschutz und Aufbewahrungsdauer festlegen.
- **Bootstrap 6** ist eine Alpha-Version (ADR 0004).
- **`AllowedHosts`** auf die echten Hostnamen setzen (Review L5).
- **Mail-Wiederholungen** auch für TLS-, Protokoll- und Zeitüberschreitungsfehler, endgültige Fehler alarmieren (Review L4).
- **Mail je Empfänger begrenzen** und IPv6 im Rate Limit nach /64 zusammenfassen (Review L3).
- Offene Befunde aus [review-2026-11.md](review-2026-11.md) entscheiden.
