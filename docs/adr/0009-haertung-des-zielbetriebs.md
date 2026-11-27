# 0009 – Härtung des Zielbetriebs

Status: angenommen (2026-11-27)

## Kontext
Der Zielbetrieb aus [ADR 0008](0008-zielbetrieb-mit-compose.md) lief mit unverschlüsselten Data-Protection-Schlüsseln, dem Verwalterkonto der Datenbank, einer Datenbankverbindung ohne TLS, ohne Sicherheitsheader der Oberfläche und ohne Einschränkungen der Container ([Spec](../../UserStories/specs/production-runtime.openspec.md)).

## Entscheidung
- **Schlüssel verschlüsselt** mit einem Zertifikat des Betriebs (eingebaute X.509-Verschlüsselung). Frühere Paare stehen zum Entschlüsseln in einer eigenen Datei und müssen **dauerhaft** bleiben.
- **Eigene Startprüfung (`KeyRingCheck`):** Mit einem unpassenden Zertifikat legte .NET im Versuch offenbar stillschweigend neue Schlüssel an. Die Prüfung liest vor allen anderen Diensten jeden vorhandenen Schlüssel und bricht sonst den Start ab.
- **Drei Datenbankkonten:** Verwalter (nur Einrichtung und Notfall), `app_owner` (nur Schemaschritt), `app_api` (laufende API). Der Schemaschritt vergibt die Rechte nach jeder Migration in einer Transaktion. Beim Admin-Protokoll darf die API nur lesen und anfügen. Es gibt bewusst keine Standardrechte für künftige Tabellen.
- **Datenbank-TLS:** Über das Netz nur `hostssl`. Die Anwendung verlangt `VerifyFull` mit eigener Zertifizierungsstelle; eine schwächere Einstellung verhindert den Start. PostgreSQL bekommt eine Kopie des Schlüssels mit engen Rechten im flüchtigen Speicher.
- **Header am Eingang auf Server-Ebene,** Werte je Pfad über `map`. Ein `add_header` in einem `location` ersetzte alle Vorgaben. Gleichnamige Header der API werden ausgeblendet.
- **Strenge Content-Security-Policy** ohne `unsafe-inline` und `unsafe-eval`. Der Build verzichtet auf „critical CSS“ (Inline-Skript). Stile, die Angular zur Laufzeit einfügt, bekommen eine Nonce je Antwort (`sub_filter` auf `<app-root>`); die Seite wird deshalb nicht zwischengespeichert.
- **Container:** nur lesbares Dateisystem, alle Capabilities entzogen, `no-new-privileges`, Grenzen für Arbeitsspeicher und Prozesse. Auch die Datenbank startet nicht als Root. **Es gibt keine Ausnahme.**

## Verworfen
- `unsafe-inline` für Stile (einfacher, aber schwächer).
- Schlüsselspeicher eines Anbieters (Hosting offen).
- Datenbank ohne TLS, weil sie auf demselben Server läuft (soll auch nach einer Trennung gelten).

## Konsequenzen
- Der Betrieb braucht zwei weitere Zertifikate (Schlüsselzertifikat, Datenbankzertifikat) und 14 Geheimnisdateien. **Gehen die Schlüsselzertifikate verloren, ist die 2FA aller Konten unbrauchbar.**
- Die Konten entstehen nur beim ersten Start einer leeren Datenbank. Installationen aus Etappe 1 werden nicht umgezogen (Annahme: Es gibt keine mit echten Daten).
- Eine neue Tabelle erhält Rechte erst durch den Schemaschritt. Soll eine weitere Tabelle nur ergänzbar sein, gehört der Entzug in `ApiRoleGrants`.
- Der Schutz des Admin-Protokolls wirkt nur gegen die Rechte der API. Verwalterkonto, `app_owner` und Zugriff auf den Server können es ändern.
- Die Verbindung zwischen Eingang und API bleibt im Netz der Container unverschlüsselt.
- Eine neue Bibliothek, die Inline-Skripte oder Stile ohne Nonce braucht, fällt im Browsertest auf. Die Richtlinie wird dann nicht ohne Entscheidung gelockert.
- HSTS bindet Browser ein Jahr an ein gültiges Zertifikat für den Namen.

## Hinweis zu Tests
Eine von Playwright nachgestellte fremde Seite gilt in Chrome als öffentlich und darf lokale Adressen gar nicht erreichen. Der Test zum Einbetten war dadurch ohne `frame-ancestors` grün. Er liefert die fremde Seite jetzt wirklich auf `127.0.0.1` aus.
