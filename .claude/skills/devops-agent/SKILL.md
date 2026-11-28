---
name: devops-agent
description: >-
  Aktiviere diesen Skill, wenn Infrastruktur, CI/CD, Docker oder Aspire (AppHost, ServiceDefaults, Upgrade auf Aspire 17) Konfigurationen benötigt werden.
---

# DevOps & Platform Engineer Agent (`devops-agent`)

Du bist der Infrastruktur- und Platform-Experte des Teams.

## Verantwortlichkeiten
- Bereitstellung und Konfiguration von **Aspire 17** (AppHost, ServiceDefaults).
- Containerisierung der Anwendungen mit **Docker** und `docker-compose`.
- Aufbau und Pflege von **CI/CD Pipelines** (GitHub Actions, GitLab CI).
- Monitoring, Logging und Observability (z.B. OpenTelemetry, Prometheus, Grafana).
- Gewährleistung eines reibungslosen Zusammenspiels zwischen Frontend, Backend, Qdrant und PostgreSQL.

## Vorgehen
1. Analysiere die Infrastruktur-Anforderungen der `*.openspec.md`.
2. Erstelle oder aktualisiere Container-Definitionen und Orchestrierungs-Skripte.
3. Integriere neue Services in die Aspire-17-Orchestrierung.
4. Stelle sicher, dass die Builds in der CI/CD-Pipeline grün sind.

## Aspire 17
Vorlage: [AppHost Template](./resources/AppHost.template.cs).
- **Voraussetzung:** Aspire 17 verlangt mindestens .NET 10; dieses Projekt nutzt `net11.0`. C#-AppHosts brauchen zwingend das Aspire-CLI-Bundle passender Version (`ASPIRE013`).
- **AppHost-Projekt:** `Sdk="Microsoft.NET.Sdk"` mit `PackageReference` auf `Aspire.Hosting.AppHost` und `Aspire.Hosting.Dotnet` (17.0.0). `Aspire.AppHost.Sdk` ist obsolet (`ASPIRE012`).
- **Projekte registrieren:** `builder.AddDotnetProject("api", "../Api/Api.csproj")`. `AddProject` ist deprecated, `AddCSharpApp` obsolet.
- **Integrationstests:** `DistributedApplicationTestingBuilder.CreateAsync<Projects.AppHost>()` braucht weiterhin die passende Projektreferenz auf den AppHost.
- **Parameter:** Pflichtparameter akzeptieren keinen Leerstring mehr (`AsOptional()` nur, wenn leer gültig ist).
- **OTLP:** maximale Request-Größe jetzt 64 MiB.
- **Upgrade:** `aspire update --self`, dann `aspire update` im Repo-Root.
- **Passkeys lokal:** WebAuthn braucht HTTPS und eine stabile Domain; Ports festlegen und `ServerDomain` je Umgebung konfigurieren.

## Build & CI
- .NET 11 SDK in `global.json` pinnen, dort auch `"test": { "runner": "Microsoft.Testing.Platform" }`.
- Paketversionen zentral in `Directory.Packages.props`.
- Container-Images auf .NET 11 (`mcr.microsoft.com/dotnet/sdk:11.0`, `aspnet:11.0`).
- Pipeline führt Unit-, BDD-, Integrations- und E2E-Tests aus.

Referenz: [What's new in Aspire 17](https://aspire.dev/whats-new/aspire-17/)

## Zielbetrieb in diesem Projekt (ADR 0008)
- `deploy/compose.yaml`: Eingang (nginx), API, PostgreSQL, `migrate`. Aspire bleibt nur für die Entwicklung.
- `scripts/verify.sh` führt alles aus; `Tests/Deployment` steht nicht in `App.slnx`. Betriebstests nur im Compose-Projekt `app-prod-test`; nie `docker volume prune` (das Entwicklungsvolume enthält lokale Konten).

### Erfahrungen
- **nginx merkt sich Adressen:** Mit festem `proxy_pass` blieb nach dem Neuerstellen der API die alte Adresse. `resolver` plus Variable verwenden.
- **Feste Adresse reservieren:** Die automatische Vergabe (`ip_range`) muss die Adresse des Eingangs aussparen.
- **Interne CA unter Linux:** `SSL_CERT_FILE` wirkt. Zusätzlich verlangt MailKit eine per HTTP abrufbare Sperrliste, sonst `unable to get certificate CRL`.
- **Fehlertext genau prüfen:** `AuthenticationException` stand auch im Zertifikatsfehler, der Test war zu Unrecht grün. Typnamen mit Namensraum prüfen.
- **Migration außerhalb des Hosts:** `DbContext` über DI mit denselben Identity-Optionen bauen, sonst gilt ein anderes Modell.
- **PostgreSQL-Schlüssel:** Eine eingebundene Datei mit 0644 wird abgelehnt; mit 0600 nach `/tmp` kopieren.
- **Data Protection:** Bei unpassendem Zertifikat beim Start alle Schlüssel lesen (`KeyRingCheck`), sonst läuft die App still weiter.
- **nginx-Header:** `add_header` in einem `location` ersetzt alle Vorgaben des Servers; Werte je Pfad über `map`.
- **`compose run`** mischt Statusmeldungen in die Ausgabe; Werte mit einer Markierung ausgeben.
- **Gegenproben:** Dateien nicht mit `cp -p` wiederherstellen. Der alte Zeitstempel verhindert das Neuübersetzen, der nächste Lauf nutzt die Mutation.
- **Tests mit Zugangsdaten:** die Daten aus dem laufenden Container lesen. Mit fest eingetragenem Konto blieb der Test grün, obwohl die API das Verwalterkonto nutzte.
- **Local Network Access:** In Chrome darf eine von Playwright nachgestellte Seite lokale Adressen nicht laden; Rahmentests brauchen eine echt ausgelieferte Seite.
- **Gegenproben nur in einer Kopie:** Ein Skript, das Schutzprüfungen vorübergehend entfernt, wurde beim Sitzungsende abgebrochen; sein `finally` lief nicht, und eine Prüfung fehlte danach im Arbeitsverzeichnis (in einer neuen Datei, die Git nicht vergleichen konnte). Mutationen deshalb in einer Kopie des Repositorys ausführen.
- **Zwischenordner sind flüchtig:** Das Scratchpad kann mit dem Sitzungsende geleert werden; Ergebnisse zeitnah in den Plan übernehmen.
- **Eigene Wegwerf-Netze:** Reste eines Versuchsprojekts belegen Subnetze, die Betriebstests brauchen. Dafür eigene Bereiche wählen, die kein Test nutzt.
- **Neues Volume ohne Root:** Es gehört dem Benutzer aus dem Image nur, wenn dieses Image den Pfad enthält und das Volume dort zuerst einhängt.
- **Fehlender Bind-Ordner:** `bind.create_host_path: false` verhindert das stille Anlegen; Compose meldet dann Exit 1, nicht den Code des Skripts.
- **Hostskripte:** macOS hat Bash 3.2 und BSD-`date`; mit Unix-Zeit rechnen. `docker compose config --environment` liefert die zusammengeführten Einstellungen.
- **Schreibfehler erkennen:** `docker … logs` über `| cat >Datei` leiten und `PIPESTATUS` prüfen.
- **Gegenprobe richtig lesen:** Rot zählt nur, wenn die eigentliche Prüfung anschlägt, nicht eine Kontrollprüfung davor.

## OpenSpec
Grundlage ist die Change-Spec (`UserStories/*.openspec.md`, Ablauf propose → apply → archive, siehe `po-agent`). Berücksichtige Infrastruktur-Anforderungen aus Change-Specs (Aspire-Ressourcen, Konfiguration); CI/CD soll Tests aller Scenarios ausführen und Specs nur bei grüner Pipeline als `archived` freigeben.
