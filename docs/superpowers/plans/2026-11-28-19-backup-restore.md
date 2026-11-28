# Sicherung und Wiederherstellung – Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Der Betrieb erstellt täglich eine verschlüsselte und signierte Sicherung, erfährt, wenn keine gültige vorliegt, und stellt sie in eine leere Umgebung wieder her, ohne alte Anmeldungen wiederzubeleben.

**Architecture:** Drei Shellskripte laufen in Containern aus dem vorhandenen PostgreSQL-Image (Compose-Profil `backup`) und nutzen `pg_dump`, `pg_restore` und GnuPG. Die Wiederherstellung hinterlässt eine Markierung in der Datenbank; der Schemaschritt (.NET, Infrastructure) setzt daraufhin Sitzungen und Nachrichten zurück, und die API startet nicht, solange die Markierung da ist. Ein Hostskript `deploy/ops.sh` ist der einzige Befehl für den Betrieb.

**Tech Stack:** Docker Compose, `postgres:18.6` (GnuPG 2.4.7, Bash), .NET 11, EF Core 11, TUnit, Playwright mit installiertem Chrome.

**Spec:** `UserStories/archive/2026-11-28-backup-restore.openspec.md` (Annahmen mit der Freigabe dieses Plans bestätigt).

## Beim Planen erprobt (2026-11-28, Wegwerf-Container, keine vorhandenen Daten)
| Frage | Ergebnis |
|---|---|
| `openssl cms -encrypt` 1 GiB, Grenze 256 MiB | gelingt (Spitze ~9 MB) |
| `openssl cms -decrypt` 1 GiB, Grenze 256 MiB | **abgebrochen (Speicher)**; 256 MiB Daten brauchten laut Containerzähler ~1,1 GiB |
| GnuPG 1 GiB hin und zurück, Grenze 256 MiB | gelingt, Spitze ~18 MB |
| GnuPG bei veränderten Daten | Fehler, **aber vorher schon 64 KiB Klartext** → erst Signatur und Prüfsummen, dann Probe-Entschlüsseln |
| Verschlüsseln mit `--recipient-file` ohne Import | gelingt; Server kann nicht entschlüsseln |
| `--verify` mit leerem Schlüsselbund plus vertrautem Schlüssel | richtig: `VALIDSIG`, Exit 0; fremd: `NO_PUBKEY`, Exit 2; verändert: `BADSIG`, Exit 1 |
| Privater Schlüssel mit Passwort aus Datei (`--pinentry-mode loopback`) | gelingt; falsches Passwort Exit 2 |
| Als 1654, nur lesbar, ohne Capabilities | GnuPG, `pg_dump`, Lesen der Schlüsseldateien (`0600`, Besitzer 1654) gelingen |
| Neues Schlüssel-Volume zuerst im PostgreSQL-Image | gehört Root, **nicht beschreibbar**; hängt zuerst das API-Image ein, gehört es 1654 |
| Schlüssel übertragen mit `tar -xf - --no-same-owner --no-overwrite-dir` | gelingt, Rechte bleiben |
| Anonymes Volume unter `/var/tmp` | für 1654 beschreibbar (`1777` aus dem Image) |
| `pg_dump` als `app_api` | **scheitert** an `__EFMigrationsHistory` |
| `pg_dump` mit nur `USAGE` und `SELECT` (Tabellen, Sequenzen) | gelingt; Schreiben, Schemaänderung, `TEMP`, `nextval` werden abgelehnt |
| `pg_restore --single-transaction` als `app_owner` mit `--no-owner --no-privileges` | vollständig: gelingt; abgeschnitten oder Quelle bricht ab: Exit 1, **0 Relationen** |
| Schemaschritt danach | Rechte der API wie vorher; API startet |
| Compose `bind.create_host_path: false`, Ordner fehlt | Abbruch ohne Anlegen, **Exit 1** → Hostskript muss daraus beim Prüfen 2 machen |

**Nicht erprobt:** die Skripte dieses Plans als Ganzes, `depends_on`/Profile in der echten Zusammenstellung, ob fehlende Dateien ungenutzter Compose-Secrets `up` stören, API-Start mit **wiederhergestellten** Schlüsseln, Linux-Dateirechte des Zielordners (nur Docker Desktop auf arm64). Der Plancode ist nicht gebaut.

## Downloads
**Keine.** Nur vorhandene Images mit unverändertem Digest und vorhandene Pakete. Jedes neue Paket oder Image: anhalten und fragen.

## Global Constraints
- Branch `feature/account-authentication`; **nicht pushen, nicht mergen, nichts deployen.** Conventional Commits mit `Co-Authored-By: Claude Sonnet 5.5 <noreply@anthropic.com>`. Commit nur nach grünem Lauf (`&&`).
- Test vor Implementierung, jeden neuen Test zuerst rot sehen. Alle Tests in `Tests/`.
- **Keine Schlüssel, Passwörter, Sicherungen oder Inhalte** in Repository, Images, Logs oder Ausgaben.
- Keine eigene Kryptografie. Signatur- und Prüfsummenprüfung sind nicht abschaltbar. **Keine Testhaken** in den Skripten (keine verstellbare Uhr, kein Überspringen); Tests erzeugen alte oder kaputte Sicherungen von außen.
- Neue Datenbankrechte nur die genehmigten für `app_backup` (`CONNECT`, `USAGE`, `SELECT`). Die API bekommt keine neuen Rechte und keinen Zugriff auf Schlüssel oder Zielordner der Sicherung.
- Alle neuen Container: kein Root, keine Capabilities, Dateisystem nur lesbar, Speicher- und Prozessgrenze.
- **Haltepunkte (anhalten und fragen):** eine Requirement ist so nicht erfüllbar; ein weiteres Recht, Root, eine Capability oder eigene Kryptografie wäre nötig; eine Schutzprüfung müsste gelockert werden.
- `app-postgres-data` enthält ein echtes lokales Konto: **nicht anfassen**. Betriebstests nur in Projekten `app-prod-test*`. Kein `docker system prune`, kein `docker volume prune`.
- Löschbefehle, die die Sicherheitsprüfung sperrt, nicht umgehen; dem User überlassen.

## Review-Grundsätze (ungeklärte Ränder, bei der Umsetzung beachten)
- Der Name einer Sicherung ist Eingabe von außen: überall gegen das Muster prüfen, bevor er in einen Pfad kommt.
- Wer in den Zielordner schreiben kann, kann Dateien während der Wiederherstellung austauschen. Deshalb **erst kopieren, dann die Kopie prüfen und verwenden**.
- **Frische Sitzungen:** Der Security Stamp wird erst geprüft, wenn ein Cookie älter als `Auth:SecurityStampInterval` ist (im Code auf höchstens 1 Minute begrenzt). Der Schemaschritt wartet deshalb nach einer Wiederherstellung **61 Sekunden**, bevor er zurücksetzt und die Markierung entfernt. So ist jedes vorher ausgestellte Cookie beim ersten Zugriff alt genug, um geprüft zu werden. Erst warten, dann zurücksetzen: Ein Abbruch beim Warten lässt die Markierung stehen. (Aus dem Verhalten von ASP.NET Core abgeleitet, nicht erprobt; Gegenprobe q belegt es.)
- Fehlertexte von `pg_dump` und `pg_restore` können Datenwerte enthalten: nie ausgeben.
- Nichts unter `/backup` rekursiv löschen: nur die vier bekannten Dateinamen, dann `rmdir`.

## Dateien
| Datei | Zweck |
|---|---|
| `deploy/backup/lib.sh` | Format, Manifest, Prüfung (gemeinsam) |
| `deploy/backup/backup.sh` | Sicherung und Aufbewahrung |
| `deploy/backup/check.sh` | Prüfbefehl |
| `deploy/backup/restore.sh` | Wiederherstellung |
| `deploy/ops.sh` | Befehl für den Betrieb auf dem Server |
| `deploy/compose.yaml`, `deploy/db/init/10-roles.sh`, `deploy/.env.example` | Dienste, Konto, Einstellungen |
| `src/Infrastructure/Database/{BackupRoleGrants,RestoreState,RestoreCheck}.cs` | Leserechte, Zurücksetzen, Startsperre |
| `src/Api/Operations/Commands.cs`, `src/Infrastructure/DependencyInjection.cs` | Einbindung |
| `Tests/Deployment/{BackupStack,BackupTests,RestoreTests,BrowserSession}.cs`, `Tests/Deployment/craft-backup.sh` | Betriebstests |
| `Tests/Deployment/Stack.cs`, `BrowserTests.cs`, `Tests/Api.Tests/{ProductionDefaults,OperationsTests}.cs` | Anpassungen |

## Format einer Sicherung
Ordner `app-backup-<YYYYMMDDTHHMMSSZ>` mit genau vier Dateien: `db.dump.gpg`, `keys.tar.gpg`, `manifest`, `manifest.sig` (abgetrennte Signatur). `manifest`:
```
format=1
name=app-backup-20261128T120000Z
created=20261128T120000Z
db.dump.gpg <sha256> <bytes>
keys.tar.gpg <sha256> <bytes>
```
Die Prüfung baut diesen Text aus Name, `created` und den tatsächlichen Dateien neu auf und vergleicht byteweise. `created` muss zum Namen passen; so lässt sich eine alte Sicherung nicht durch Umbenennen verjüngen.

---

### Task 0: Voraussetzungen

- [ ] **Step 1:** `git status --short` zeigt höchstens Spec, Plan und die Archivierung von Etappe 3.
- [ ] **Step 2:** `docker network ls --format '{{.Name}}' | grep app-prod-test-probe` liefert **nichts**. Sonst belegen die Reste der Planungsversuche die Subnetze `172.31.197/198`, die vorhandene Betriebstests brauchen. Den User bitten, sie zu entfernen; **nicht selbst löschen**.
- [ ] **Step 3:** `aspire stop --non-interactive`; `dotnet build App.slnx`.

### Task 1: Konto, das nur lesen darf

**Files:** Create `src/Infrastructure/Database/BackupRoleGrants.cs`, `Tests/Deployment/BackupTests.cs`; Modify `src/Api/Operations/Commands.cs`, `deploy/compose.yaml`, `deploy/db/init/10-roles.sh`, `Tests/Deployment/Stack.cs`, `Tests/Api.Tests/OperationsTests.cs`.

**Interfaces – Produces:** `BackupRoleGrants.ApplyAsync(AppDbContext, string)`; Einstellung `Database:BackupRole`; Secret `db_backup_password`; `Stack.BackupPassword`.

- [ ] **Step 1: Rote Tests**

`Tests/Api.Tests/OperationsTests.cs`, nach dem Muster der vorhandenen Prüfung von `Database:ApiRole`:
```csharp
    [Test]
    public async Task Migrate_RejectsAnInvalidBackupRole()
    {
        var output = new StringWriter();

        var code = await Commands.MigrateAsync(Settings(
            ("ConnectionStrings:appdb", Unreachable), ("Database:BackupRole", "boese; DROP TABLE x")), output);

        await Assert.That(code).IsEqualTo(1);
        await Assert.That(output.ToString()).Contains("Database:BackupRole");
    }
```
`Tests/Deployment/BackupTests.cs`:
```csharp
namespace App.Deployment.Tests;

[NotInParallel]
public class BackupTests
{
    [Test]
    [Arguments("INSERT INTO \"AdminAudit\"(\"TargetId\",\"Action\",\"At\") VALUES ('x','x',now())")]
    [Arguments("UPDATE \"AspNetUsers\" SET \"Email\" = 'x'")]
    [Arguments("DELETE FROM \"AdminAudit\"")]
    [Arguments("TRUNCATE \"AspNetUsers\" CASCADE")]
    [Arguments("CREATE TABLE boese(a int)")]
    [Arguments("CREATE TEMP TABLE boese(a int)")]
    [Arguments("DROP TABLE \"AspNetUsers\"")]
    [Arguments("CREATE ROLE boese")]
    [Arguments("SELECT nextval('\"AdminAudit_Id_seq\"')")]
    public async Task BackupAccount_CanOnlyRead(string sql)
    {
        var stack = await Stack.GetAsync();
        // Die Zugangsdaten, die der Dienst der Sicherung tatsächlich bekommt.
        // Mit Markierungen, weil die Ausgabe auch Meldungen von Compose enthält.
        var output = await stack.RequireAsync("run", "--rm", "--no-deps", "-T", "--entrypoint", "sh", "backup", "-c",
            "printf 'konto=%s:%s=' \"$PGUSER\" \"$(cat /run/secrets/db_backup_password)\"");
        var account = System.Text.RegularExpressions.Regex.Match(output, "konto=(\\w+):(\\w+)=");
        var (user, password) = (account.Groups[1].Value, account.Groups[2].Value);

        var read = await DatabaseTests.SqlAsync(stack, user, password, "SELECT count(*) FROM \"AspNetUsers\"");
        var result = await DatabaseTests.SqlAsync(stack, user, password, sql);

        await Assert.That(read.Code).IsEqualTo(0);
        await Assert.That(result.Code).IsNotEqualTo(0);
        await Assert.That(result.Output.Contains("permission denied") || result.Output.Contains("must be owner")).IsTrue();
    }
}
```
- [ ] **Step 2:** `dotnet test --project Tests/Api.Tests -- --treenode-filter "/*/*/OperationsTests/Migrate_RejectsAnInvalidBackupRole"` → FAIL (Exitcode 1 aus anderem Grund, Meldung ohne `Database:BackupRole`). `dotnet test --project Tests/Deployment -- --treenode-filter "/*/*/BackupTests/*"` → FAIL (`no such service: backup`).

- [ ] **Step 3: Implementierung**

`src/Infrastructure/Database/BackupRoleGrants.cs`:
```csharp
using App.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;

namespace App.Infrastructure.Database;

/// <summary>Das Konto der Sicherung darf alles lesen und sonst nichts. Nach jedem Schemaschritt, für neue Tabellen.</summary>
public static class BackupRoleGrants
{
    public static async Task ApplyAsync(AppDbContext database, string role)
    {
        if (!ApiRoleGrants.IsValidName(role)) throw new InvalidOperationException("Database:BackupRole ist kein zulässiger Name.");
        await using var transaction = await database.Database.BeginTransactionAsync();
        foreach (var statement in new[]
        {
            $"GRANT USAGE ON SCHEMA public TO {role}",
            $"GRANT SELECT ON ALL TABLES IN SCHEMA public TO {role}",
            $"GRANT SELECT ON ALL SEQUENCES IN SCHEMA public TO {role}",
        })
            await database.Database.ExecuteSqlRawAsync(statement);
        await transaction.CommitAsync();
    }
}
```
`Commands.MigrateAsync`: nach der Prüfung von `Database:ApiRole`:
```csharp
        var backupRole = configuration["Database:BackupRole"];
        if (backupRole is not null && !ApiRoleGrants.IsValidName(backupRole))
        {
            await output.WriteLineAsync(
                "Schema konnte nicht aktualisiert werden: Database:BackupRole ist kein zulässiger Name.");
            return 1;
        }
```
und nach `ApiRoleGrants.ApplyAsync`:
```csharp
            if (backupRole is not null) await BackupRoleGrants.ApplyAsync(database, backupRole);
```
`deploy/db/init/10-roles.sh`: Aufruf um `-v backup="$(cat /run/secrets/db_backup_password)"` ergänzen; im SQL:
```sql
CREATE ROLE app_backup LOGIN PASSWORD :'backup';
GRANT CONNECT ON DATABASE appdb TO app_backup;
```
`deploy/compose.yaml`: `db.secrets` um `db_backup_password` ergänzen; `migrate.environment` um `Database__BackupRole: app_backup`; oben bei den Secrets `db_backup_password: { file: "${SECRETS_DIR}/db_backup_password" }`. Neuer Block und Dienst (die übrigen Dienste folgen in Task 2, 3 und 6):
```yaml
# Sicherung: dasselbe Image wie die Datenbank, nie Teil von "up" (Profil). Aufruf über deploy/ops.sh.
x-backup: &backup
  <<: *restricted
  image: postgres:18.6@sha256:e3d24f6906d0760bf4da0dae872415391ededefad23fd471c47dc53b0ddf3c42
  profiles: [backup]
  user: "1654:1654"
  restart: "no"
  tmpfs: [/tmp]
  mem_limit: ${BACKUP_MEMORY:-256m}
  pids_limit: ${BACKUP_PIDS:-100}
```
```yaml
  backup:
    <<: *backup
    entrypoint: [bash, /opt/backup/backup.sh]
    environment:
      PGHOST: db
      PGDATABASE: appdb
      PGUSER: app_backup
      PGSSLMODE: verify-full
      PGSSLROOTCERT: /run/secrets/db-ca.crt
      PGCONNECT_TIMEOUT: "10"
      BACKUP_RETENTION_DAYS: ${BACKUP_RETENTION_DAYS-14}
    secrets: [db_backup_password, db-ca.crt, backup_signing.key, backup_encryption.pub]
    volumes:
      - ./backup:/opt/backup:ro
      - keys:/keys:ro
      - { type: bind, source: "${BACKUP_DIR:-./no-backup-dir}", target: /backup, bind: { create_host_path: false } }
    networks: [data]
```
Secrets `backup_signing.key`, `backup_signing.pub`, `backup_encryption.pub` jeweils `{ file: "${SECRETS_DIR}/<Name>" }`. `deploy/no-backup-dir` wird **nicht** angelegt: Ohne `BACKUP_DIR` scheitert die Sicherung laut.

`Tests/Deployment/Stack.cs`: Property `BackupPassword`, im Konstruktor `BackupPassword = Random()`, `Write("secrets/db_backup_password", BackupPassword)`, leere Platzhalter `Write("secrets/backup_signing.key", "")`, ebenso `backup_signing.pub`, `backup_encryption.pub` (echte Schlüssel in Task 2). `BackupPassword` in die Listen der Kennwörter in `StackTests.FailedSchemaStep_KeepsTheApiStopped` und `DatabaseTests.PlainConnection_IsRejected` (`("app_backup", stack.BackupPassword)`) aufnehmen.

- [ ] **Step 4:** Beide Befehle aus Step 2 → PASS. `dotnet test --project Tests/Deployment -- --treenode-filter "/*/*/DatabaseTests/*"` → PASS.
- [ ] **Step 5:** Prüfen, dass `up` ohne die Dateien `restore_*` und ohne `BACKUP_DIR` gelingt (die Läufe aus Step 4 belegen das, solange `.env` beides nicht setzt).

### Task 2: Sicherung erstellen

**Files:** Create `deploy/backup/lib.sh`, `deploy/backup/backup.sh`, `deploy/ops.sh`, `Tests/Deployment/BackupStack.cs`; Modify `Tests/Deployment/BackupTests.cs`, `Stack.cs`.

**Interfaces – Produces:** `deploy/ops.sh <backup|check|restore> [Name] [--confirm] [-- Compose-Optionen]`; `lib.sh`: `NAME_PATTERN`, `FILES`, `manifest_text <ordner> <name> <created>`, `use_keyring`, `epoch <created>`, `verify_backup <ordner> <name> <vertrauter-schlüssel>` (0 gültig, 1 ungültig mit `REASON`, 2 nicht prüfbar; setzt `CREATED`), `delete_backup <ordner>`; C#: `Stack.OpsAsync`, `Stack.ComposeOptions`, `BackupKeys.EnsureAsync(Stack)`, `Folder.NewBackupDirectory()`.

- [ ] **Step 1: Testhelfer**

`Stack.cs`: im Konstruktor `Directory.CreateDirectory` für `backups` und `restore`, beide mit `UnixFileMode` für alle schreib- und lesbar (der Container schreibt als 1654); in `.env` `BACKUP_DIR=<Folder>/backups` und `RESTORE_DIR=<Folder>/restore`. Ergänzen:
```csharp
    public IReadOnlyList<string> ComposeOptions =>
    [
        "-p", _project, "-f", "deploy/compose.yaml", "-f", "Tests/Deployment/compose.test.yaml",
        "--env-file", Path.Combine(Folder, ".env"),
    ];

    /// <summary>Wie der Betrieb: das Hostskript, mit den Compose-Optionen dieses Projekts.</summary>
    public Task<CommandResult> OpsAsync(IReadOnlyDictionary<string, string>? environment, params string[] arguments) =>
        Docker.RunScriptAsync(["deploy/ops.sh", .. arguments, "--", .. ComposeOptions], environment);
```
`ComposeAsync` nutzt dann `["compose", .. ComposeOptions, .. arguments]`. In `Docker.cs` den Prozessstart in `private static Task<CommandResult> StartAsync(string file, ...)` herausziehen; `RunAsync` ruft ihn mit `docker`, neu `RunScriptAsync` mit `bash`.

`Tests/Deployment/BackupStack.cs`:
```csharp
namespace App.Deployment.Tests;

/// <summary>Wegwerf-Schlüssel für Sicherungen, erzeugt wie in der Anleitung mit GnuPG aus dem vorhandenen Image.</summary>
public static class BackupKeys
{
    private const string Image =
        "postgres:18.6@sha256:e3d24f6906d0760bf4da0dae872415391ededefad23fd471c47dc53b0ddf3c42";
    public const string Passphrase = "nur-fuer-den-test";

    private const string Script = """
        set -eu
        cd /out
        make() { # name verwendung passwort
          export GNUPGHOME=$(mktemp -d /tmp/k.XXXXXX)
          gpg -q --batch --pinentry-mode loopback --passphrase "$3" --quick-generate-key "$1 <$1@test.invalid>" rsa3072 "$2" never
          gpg -q --batch --armor --export > "$1.pub"
          gpg -q --batch --pinentry-mode loopback --passphrase "$3" --armor --export-secret-keys > "$1.key"
        }
        make sign sign ""
        make enc encr "$PASSPHRASE"
        make foreign-sign sign ""
        make foreign-enc encr ""
        chmod 644 ./*
        """;

    private static readonly Lazy<Task<string>> Folder = new(GenerateAsync);

    private static async Task<string> GenerateAsync()
    {
        var folder = SharedFolder.Create("app-backup-keys-");
        var result = await Docker.RunAsync(["run", "--rm", "--pull", "never", "--network", "none",
            "--tmpfs", "/tmp", "-e", $"PASSPHRASE={Passphrase}", "-v", $"{folder}:/out",
            "--entrypoint", "bash", Image, "-c", Script]);
        return result.Code == 0 ? folder : throw new InvalidOperationException($"Schlüssel: {result.Output}");
    }

    public static async Task<string> PathAsync(string file) => Path.Combine(await Folder.Value, file);

    /// <summary>Legt die Schlüssel so ab, wie der Betrieb es tut: Server und Wiederherstellung getrennt.</summary>
    public static async Task EnsureAsync(Stack stack)
    {
        async Task CopyAsync(string from, string to) => stack.Write(to, await File.ReadAllTextAsync(await PathAsync(from)));
        await CopyAsync("sign.key", "secrets/backup_signing.key");
        await CopyAsync("sign.pub", "secrets/backup_signing.pub");
        await CopyAsync("enc.pub", "secrets/backup_encryption.pub");
        await CopyAsync("enc.key", "restore/restore_decryption.key");
        await CopyAsync("sign.pub", "restore/restore_signing.pub");
        stack.Write("restore/restore_passphrase", Passphrase);
    }
}

public static class SharedFolder
{
    /// <summary>Ordner, in den die Container als fremde Benutzer schreiben dürfen.</summary>
    public static string Create(string prefix)
    {
        var path = Directory.CreateTempSubdirectory(prefix).FullName;
        Open(path);
        return path;
    }

    public static void Open(string path)
    {
        if (!OperatingSystem.IsWindows())
            File.SetUnixFileMode(path, (UnixFileMode)511); // 0777, nur Wegwerfordner der Tests
    }
}
```

- [ ] **Step 2: Rote Tests** (in `BackupTests`)
```csharp
    internal static async Task<(Stack Stack, string Folder, Dictionary<string, string> Environment)> ArrangeAsync()
    {
        var stack = await Stack.GetAsync();
        await BackupKeys.EnsureAsync(stack);
        var folder = SharedFolder.Create("app-backups-");
        return (stack, folder, new() { ["BACKUP_DIR"] = folder });
    }

    internal static string[] Backups(string folder) => [.. Directory.GetDirectories(folder, "app-backup-*")
        .Select(Path.GetFileName).Order()!];

    [Test]
    public async Task Backup_RunsWhileTheApplicationServes()
    {
        var (stack, folder, environment) = await ArrangeAsync();
        using var visitor = new Visitor(stack);
        var address = Visitor.NewAddress();
        await visitor.CreateAccountAsync(address);

        var backup = stack.OpsAsync(environment, "backup");
        var answers = new List<HttpStatusCode>();
        do answers.Add((await visitor.GetAsync("/api/auth/antiforgery")).StatusCode);
        while (!backup.IsCompleted && await Task.Delay(300).ContinueWith(_ => true));
        var result = await backup;

        await Assert.That(result.Code).IsEqualTo(0);
        await Assert.That(answers).IsNotEmpty();
        await Assert.That(answers.Distinct()).IsEquivalentTo([HttpStatusCode.NoContent]);
        var name = Backups(folder).Single();
        await Assert.That(Directory.GetFiles(Path.Combine(folder, name)).Select(Path.GetFileName).Order())
            .IsEquivalentTo(["db.dump.gpg", "keys.tar.gpg", "manifest", "manifest.sig"]);
        await Assert.That(Directory.GetFileSystemEntries(folder).Length).IsEqualTo(1); // kein Zwischenstand
    }

    [Test]
    public async Task Backup_RevealsNothing()
    {
        var (stack, folder, environment) = await ArrangeAsync();
        using var visitor = new Visitor(stack);
        var address = Visitor.NewAddress();
        await visitor.CreateAccountAsync(address);

        var result = await stack.OpsAsync(environment, "backup");

        await Assert.That(result.Code).IsEqualTo(0);
        var everything = string.Concat(Directory.GetFiles(folder, "*", SearchOption.AllDirectories)
            .Select(f => System.Text.Encoding.Latin1.GetString(File.ReadAllBytes(f))));
        foreach (var text in new[] { address, "AspNetUsers", "AQAAAA", "<key id=", "PGDMP", stack.BackupPassword })
        {
            await Assert.That(everything.Contains(text, StringComparison.Ordinal)).IsFalse();
            await Assert.That(result.Output).DoesNotContain(text);
        }
    }

    [Test]
    public async Task FailedBackup_LeavesEarlierOnes()
    {
        var (stack, folder, environment) = await ArrangeAsync();
        await Assert.That((await stack.OpsAsync(environment, "backup")).Code).IsEqualTo(0);
        var before = Snapshot(folder);
        try
        {
            await stack.RequireAsync("stop", "db");

            var result = await stack.OpsAsync(environment, "backup");

            await Assert.That(result.Code).IsNotEqualTo(0);
            await Assert.That(result.Output).Contains("Datenbank konnte nicht gesichert werden");
            await Assert.That(result.Output).DoesNotContain(stack.BackupPassword);
            await Assert.That(Snapshot(folder)).IsEqualTo(before);
        }
        finally { await stack.UpAsync(); }
    }

    internal static string Snapshot(string folder) => string.Join('\n',
        Directory.GetFileSystemEntries(folder, "*", SearchOption.AllDirectories).Order().Select(e => File.Exists(e)
            ? $"{e} {Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(e)))}" : e));

    [Test]
    [Arguments("backup_encryption.pub", "")]
    [Arguments("backup_encryption.pub", "unsinn")]
    [Arguments("backup_signing.key", "")]
    [Arguments("backup_signing.key", "unsinn")]
    public async Task UnusableKeys_WriteNothing(string name, string content)
    {
        var (stack, folder, environment) = await ArrangeAsync();
        stack.Write($"secrets/{name}", content);
        try
        {
            var result = await stack.OpsAsync(environment, "backup");

            await Assert.That(result.Code).IsNotEqualTo(0);
            await Assert.That(result.Output).Contains(name);
            await Assert.That(Directory.GetFileSystemEntries(folder)).IsEmpty();
        }
        finally { await BackupKeys.EnsureAsync(stack); }
    }
```
- [ ] **Step 3:** `dotnet test --project Tests/Deployment -- --treenode-filter "/*/*/BackupTests/*"` → die neuen Tests FAIL (`deploy/ops.sh: No such file`).

- [ ] **Step 4: Implementierung**

`deploy/ops.sh`:
```bash
#!/usr/bin/env bash
# Sicherung, Prüfung und Wiederherstellung auf dem Server.
#   deploy/ops.sh backup
#   deploy/ops.sh check
#   deploy/ops.sh restore <Name der Sicherung> [--confirm]
# Andere Compose-Optionen hinter "--"; ohne Angabe gelten deploy/compose.yaml und deploy/.env.
set -uo pipefail
cd "$(dirname "$0")/.." || exit 2

arguments=()
while [ $# -gt 0 ] && [ "$1" != "--" ]; do arguments+=("$1"); shift; done
if [ $# -gt 0 ]; then shift; fi
compose=("$@")
if [ ${#compose[@]} -eq 0 ]; then compose=(-f deploy/compose.yaml --env-file deploy/.env); fi
dc() { docker compose "${compose[@]}" "$@"; }

case "${arguments[0]:-}" in
  backup)
    dc run --rm --no-deps -T backup
    ;;
  check)
    output=$(dc run --rm --no-deps -T backup-check 2>&1)
    code=$?
    printf '%s\n' "$output"
    # Nur das Ergebnis des Skripts zählt. Scheitert schon Docker (etwa am fehlenden Ordner), ist nichts geprüft.
    if ! grep -qx "backup-check: result=$code" <<<"$output"; then
      echo "Prüfung nicht möglich."
      exit 2
    fi
    exit "$code"
    ;;
  restore)
    if [ ${#arguments[@]} -lt 2 ]; then echo "Name der Sicherung fehlt."; exit 1; fi
    dc up -d --wait db || exit 1
    # Das Volume der Schlüssel gehört nur dann dem Benutzer der Anwendung, wenn ihr Image es zuerst einhängt.
    dc run --rm --no-deps -T --entrypoint true api || exit 1
    dc run --rm --no-deps -T restore "${arguments[@]:1}"
    ;;
  *)
    echo "Aufruf: deploy/ops.sh backup | check | restore <Name> [--confirm]"
    exit 2
    ;;
esac
```
`chmod +x deploy/ops.sh`.

`deploy/backup/lib.sh`:
```bash
# Gemeinsam für Sicherung, Prüfung und Wiederherstellung. Wird mit "source" geladen.
NAME_PATTERN='^app-backup-[0-9]{8}T[0-9]{6}Z$'
FILES=(db.dump.gpg keys.tar.gpg)
ALL_FILES=(db.dump.gpg keys.tar.gpg manifest manifest.sig)

fail() { printf '%s\n' "$*"; exit 1; }

# Meldungen von GnuPG können Kennungen enthalten; die Skripte geben eigene Meldungen aus.
gpgq() { gpg --batch --quiet --no-tty --no-auto-key-retrieve "$@" 2>/dev/null; }

use_keyring() { GNUPGHOME=$(mktemp -d /tmp/gnupg.XXXXXX) && export GNUPGHOME; }

epoch() { date -u -d "${1:0:4}-${1:4:2}-${1:6:2} ${1:9:2}:${1:11:2}:${1:13:2}" +%s; }

manifest_text() { # ordner name created
  local file sum size
  printf 'format=1\nname=%s\ncreated=%s\n' "$2" "$3"
  for file in "${FILES[@]}"; do
    sum=$(sha256sum "$1/$file") || return 1
    size=$(stat -c %s "$1/$file") || return 1
    printf '%s %s %s\n' "$file" "${sum%% *}" "$size"
  done
}

# Genau die vier Dateien, nichts sonst, keine Verknüpfungen.
has_layout() { # ordner
  local file
  [ -d "$1" ] && [ ! -L "$1" ] || return 1
  for file in "${ALL_FILES[@]}"; do [ -f "$1/$file" ] && [ ! -L "$1/$file" ] || return 1; done
  [ "$(find "$1" -mindepth 1 -maxdepth 1 | wc -l)" -eq ${#ALL_FILES[@]} ]
}

# 0 gültig (setzt CREATED), 1 ungültig (setzt REASON), 2 nicht prüfbar. "name" ist der erwartete Ordnername.
verify_backup() { # ordner name vertrauter-schlüssel
  local status
  REASON=""
  CREATED=""
  [[ $2 =~ $NAME_PATTERN ]] || { REASON="kein Name einer Sicherung"; return 1; }
  has_layout "$1" || { REASON="unvollständig oder mit fremden Dateien"; return 1; }
  # Der Schlüsselbund enthält nur die vom Betrieb angegebenen Schlüssel: Nur ihre Signaturen sind gültig.
  use_keyring || return 2
  gpgq --import "$3" || { REASON="der vertraute Schlüssel zum Prüfen ist unbrauchbar"; return 2; }
  status=$(gpg --batch --quiet --no-tty --no-auto-key-retrieve --status-fd 1 \
    --verify "$1/manifest.sig" "$1/manifest" 2>/dev/null) || { REASON="Signatur ungültig oder fremd"; return 1; }
  grep -q '^\[GNUPG:\] VALIDSIG ' <<<"$status" || { REASON="Signatur ungültig oder fremd"; return 1; }
  if grep -qE '^\[GNUPG:\] (EXPKEYSIG|REVKEYSIG|BADSIG|ERRSIG) ' <<<"$status"; then
    REASON="Signatur ungültig oder fremd"
    return 1
  fi
  CREATED=$(sed -n 's/^created=//p' "$1/manifest")
  [ "app-backup-$CREATED" = "$2" ] || { REASON="Zeitpunkt passt nicht zum Namen"; return 1; }
  cmp -s "$1/manifest" <(manifest_text "$1" "$2" "$CREATED") || { REASON="Inhalt verändert oder abgeschnitten"; return 1; }
}

# Nie rekursiv: nur die bekannten Dateien, dann den leeren Ordner.
delete_backup() { # ordner
  local file
  for file in "${ALL_FILES[@]}"; do rm -f -- "$1/$file"; done
  rmdir -- "$1"
}
```
`deploy/backup/backup.sh`:
```bash
#!/usr/bin/env bash
# Schreibt eine verschlüsselte und signierte Sicherung nach /backup. Nichts Unverschlüsseltes wird gespeichert.
set -uo pipefail
source /opt/backup/lib.sh

[ -d /backup ] && [ -w /backup ] || fail "BACKUP_DIR ist für den Benutzer 1654 nicht beschreibbar."
use_keyring || fail "Kein Arbeitsverzeichnis für GnuPG."
gpgq --import /run/secrets/backup_signing.key && printf x | gpgq --detach-sign >/dev/null \
  || fail "backup_signing.key fehlt oder ist unbrauchbar (privater Schlüssel zum Signieren ohne Passwort)."
encrypt() { gpgq --trust-model always --compress-algo none --recipient-file /run/secrets/backup_encryption.pub --encrypt; }
printf x | encrypt >/dev/null || fail "backup_encryption.pub fehlt oder ist unbrauchbar (öffentlicher Schlüssel)."
compgen -G '/keys/key-*.xml' >/dev/null || fail "Es gibt keine Schlüssel der Anwendung zu sichern."

created=$(date -u +%Y%m%dT%H%M%SZ)
name="app-backup-$created"
[ ! -e "/backup/$name" ] || fail "$name gibt es schon."
work=$(mktemp -d "/backup/.partial-$name.XXXXXX") || fail "Im Zielordner lässt sich nichts anlegen."
trap '[ -d "$work" ] && delete_backup "$work"' EXIT

PGPASSWORD=$(cat /run/secrets/db_backup_password)
export PGPASSWORD
# Zuerst die Datenbank, dann die Schlüssel: Schlüssel kommen nur hinzu, so sind alle benötigten enthalten.
# Fehlertexte können Datenwerte enthalten und werden deshalb nicht ausgegeben.
pg_dump --format=custom 2>/dev/null | encrypt >"$work/db.dump.gpg" \
  || fail "Datenbank konnte nicht gesichert werden (Verbindung, Konto app_backup und Rechte prüfen)."
tar -C /keys -cf - . 2>/dev/null | encrypt >"$work/keys.tar.gpg" || fail "Die Schlüssel konnten nicht gesichert werden."
manifest_text "$work" "$name" "$created" >"$work/manifest" || fail "Prüfsummen konnten nicht gebildet werden."
gpgq --detach-sign --output "$work/manifest.sig" "$work/manifest" || fail "Die Sicherung konnte nicht signiert werden."
sync
chmod 0755 "$work" && mv -T "$work" "/backup/$name" || fail "Die Sicherung konnte nicht abgelegt werden."
printf 'Sicherung erstellt: %s\n' "$name"
```
- [ ] **Step 5:** Befehl aus Step 3 → PASS. Scheitert `mv`, `chmod` oder der Compose-Aufruf an Rechten: Ursache untersuchen, **keine** Rechte erweitern (Haltepunkt).

### Task 3: Prüfbefehl

**Files:** Create `deploy/backup/check.sh`, `Tests/Deployment/craft-backup.sh`; Modify `deploy/compose.yaml`, `BackupTests.cs`, `BackupStack.cs`.

- [ ] **Step 1: Helfer für alte und fremde Sicherungen**

`Tests/Deployment/craft-backup.sh` (läuft im Testcontainer, nutzt `lib.sh` des Produkts):
```bash
#!/usr/bin/env bash
# Nur für Tests: benennt eine Sicherung auf einen anderen Zeitpunkt um und signiert sie neu.
#   craft-backup.sh <vorhandener Name> <neuer Zeitpunkt> <privater Signierschlüssel|-> [kaputte Datenbank]
set -euo pipefail
source /opt/backup/lib.sh
source_name=$1 created=$2 key=$3 broken=${4:-}
name="app-backup-$created"
mkdir "/backup/$name"
for file in "${FILES[@]}"; do cp "/backup/$source_name/$file" "/backup/$name/$file"; done
use_keyring
if [ -n "$broken" ]; then
  echo "kein Datenbankabzug" | gpg -q --batch --trust-model always --recipient-file /craft/enc.pub --encrypt >"/backup/$name/db.dump.gpg"
fi
manifest_text "/backup/$name" "$name" "$created" >"/backup/$name/manifest"
if [ "$key" != "-" ]; then
  gpg -q --batch --import "/craft/$key"
  gpg -q --batch --detach-sign --output "/backup/$name/manifest.sig" "/backup/$name/manifest"
fi
chmod 755 "/backup/$name"; chmod 644 "/backup/$name"/*
```
`BackupStack.cs`:
```csharp
public static class CraftedBackup
{
    public static string Stamp(TimeSpan age) => (DateTimeOffset.UtcNow - age).ToString("yyyyMMdd'T'HHmmss'Z'");

    public static async Task<string> CreateAsync(
        string folder, string from, TimeSpan age, string signingKey = "sign.key", bool brokenDatabase = false)
    {
        var created = Stamp(age);
        var keys = Path.GetDirectoryName(await BackupKeys.PathAsync("sign.key"))!;
        var result = await Docker.RunAsync(["run", "--rm", "--pull", "never", "--network", "none", "--user", "1654:1654",
            "--tmpfs", "/tmp", "-v", $"{folder}:/backup", "-v", $"{keys}:/craft:ro",
            "-v", $"{Path.Combine(Docker.Root, "deploy/backup")}:/opt/backup:ro",
            "-v", $"{Path.Combine(Docker.Root, "Tests/Deployment/craft-backup.sh")}:/craft.sh:ro",
            "--entrypoint", "bash", BackupKeys.Image, "/craft.sh", from, created, signingKey,
            .. brokenDatabase ? new[] { "broken" } : []]);
        return result.Code == 0 ? $"app-backup-{created}" : throw new InvalidOperationException(result.Output);
    }

    /// <summary>Entfernt die echte Vorlage, damit die nachgestellte die neueste ist.</summary>
    public static void Remove(string folder, string name) => Directory.Delete(Path.Combine(folder, name), recursive: true);
}
```
(`BackupKeys.Image` dafür auf `internal` setzen.)

- [ ] **Step 2: Rote Tests**
```csharp
    private static async Task<(Stack Stack, string Folder, Dictionary<string, string> Environment, string Name)> WithBackupAsync()
    {
        var (stack, folder, environment) = await ArrangeAsync();
        var result = await stack.OpsAsync(environment, "backup");
        await Assert.That(result.Code).IsEqualTo(0);
        return (stack, folder, environment, Backups(folder).Single());
    }

    [Test]
    public async Task CurrentBackup_PassesTheCheck()
    {
        var (stack, _, environment, name) = await WithBackupAsync();

        var check = await stack.OpsAsync(environment, "check");

        await Assert.That(check.Code).IsEqualTo(0);
        await Assert.That(check.Output).Contains(name).And.Contains("Alter");
    }

    [Test]
    public async Task OldBackup_FailsTheCheck_EvenWhenItsFilesAreNew()
    {
        var (stack, folder, environment, name) = await WithBackupAsync();
        var old = await CraftedBackup.CreateAsync(folder, name, TimeSpan.FromHours(27));
        CraftedBackup.Remove(folder, name); // übrig bleibt eine alte Sicherung mit neuen Dateien

        var check = await stack.OpsAsync(environment, "check");

        await Assert.That(check.Code).IsEqualTo(1);
        await Assert.That(check.Output).Contains("zu alt").And.Contains(old);
    }

    [Test]
    public async Task NoBackup_FailsTheCheck()
    {
        var (stack, _, environment) = await ArrangeAsync();

        var check = await stack.OpsAsync(environment, "check");

        await Assert.That(check.Code).IsEqualTo(1);
        await Assert.That(check.Output).Contains("Keine Sicherung");
    }

    [Test]
    [Arguments("damaged", "verändert")]
    [Arguments("foreign", "Signatur")]
    [Arguments("unsigned", "unvollständig")]
    [Arguments("renamed", "Zeitpunkt passt nicht")]
    [Arguments("future", "Zukunft")]
    public async Task UntrustedLatestBackup_FailsTheCheck(string kind, string reason)
    {
        var (stack, folder, environment, name) = await WithBackupAsync();
        await Task.Delay(1100); // neuer Zeitpunkt im Namen
        switch (kind)
        {
            case "damaged":
                var damaged = await CraftedBackup.CreateAsync(folder, name, TimeSpan.Zero);
                await using (var file = File.Open(Path.Combine(folder, damaged, "db.dump.gpg"), FileMode.Append))
                    file.WriteByte(1);
                break;
            case "foreign":
                await CraftedBackup.CreateAsync(folder, name, TimeSpan.Zero, "foreign-sign.key");
                break;
            case "unsigned":
                await CraftedBackup.CreateAsync(folder, name, TimeSpan.Zero, "-");
                break;
            case "renamed":
                Directory.Move(Path.Combine(folder, name),
                    Path.Combine(folder, $"app-backup-{CraftedBackup.Stamp(TimeSpan.FromMinutes(-1))}"));
                break;
            case "future":
                await CraftedBackup.CreateAsync(folder, name, TimeSpan.FromHours(-2));
                break;
        }

        var check = await stack.OpsAsync(environment, "check");

        await Assert.That(check.Code).IsEqualTo(1);
        await Assert.That(check.Output).Contains(reason);
    }

    [Test]
    public async Task MissingFolder_MakesTheCheckImpossible()
    {
        var (stack, folder, environment) = await ArrangeAsync();
        environment["BACKUP_DIR"] = Path.Combine(folder, "gibt-es-nicht");

        var check = await stack.OpsAsync(environment, "check");

        await Assert.That(check.Code).IsEqualTo(2);
        await Assert.That(Directory.Exists(environment["BACKUP_DIR"])).IsFalse();
    }
```
- [ ] **Step 3:** Filter `BackupTests/*` → neue Tests FAIL (`no such service: backup-check`; `MissingFolder` kann schon grün sein, weil jeder Docker-Fehler 2 ergibt – das ist gewollt, die Gegenprobe in Task 7 prüft die Zeile).

- [ ] **Step 4: Implementierung**

`deploy/backup/check.sh`:
```bash
#!/usr/bin/env bash
# Prüft die neueste Sicherung. 0 in Ordnung, 1 zu alt, fehlend oder nicht vertrauenswürdig, 2 nicht prüfbar.
set -uo pipefail
source /opt/backup/lib.sh
# deploy/ops.sh erkennt an dieser Zeile, dass das Skript selbst geurteilt hat.
trap 'printf "backup-check: result=%s\n" "$?"' EXIT

MAX_AGE=$((26 * 3600))
CLOCK_SKEW=300

[ -d /backup ] && [ -r /backup ] && [ -x /backup ] || { echo "BACKUP_DIR ist nicht lesbar."; exit 2; }
latest=""
shopt -s nullglob
for path in /backup/app-backup-*; do
  base=${path##*/}
  [[ $base =~ $NAME_PATTERN ]] && [[ $base > $latest ]] && latest=$base
done
[ -n "$latest" ] || { echo "Keine Sicherung vorhanden."; exit 1; }

verify_backup "/backup/$latest" "$latest" /run/secrets/backup_signing.pub
case $? in
  0) ;;
  2) echo "Prüfung nicht möglich: $REASON."; exit 2 ;;
  *) echo "Neueste Sicherung $latest ist nicht vertrauenswürdig: $REASON."; exit 1 ;;
esac

age=$(($(date -u +%s) - $(epoch "$CREATED")))
if [ "$age" -lt $((-CLOCK_SKEW)) ]; then
  echo "Neueste Sicherung $latest trägt einen Zeitpunkt in der Zukunft."
  exit 1
fi
if [ "$age" -gt "$MAX_AGE" ]; then
  echo "Neueste Sicherung $latest ist zu alt (Alter $((age / 3600)) Stunden, erlaubt 26)."
  exit 1
fi
echo "Sicherung in Ordnung: $latest, Alter $((age / 3600)) Stunden."
```
`compose.yaml`:
```yaml
  # Prüfen braucht weder Netz noch Datenbank noch private Schlüssel.
  backup-check:
    <<: *backup
    entrypoint: [bash, /opt/backup/check.sh]
    network_mode: none
    secrets: [backup_signing.pub]
    volumes:
      - ./backup:/opt/backup:ro
      - { type: bind, source: "${BACKUP_DIR:-./no-backup-dir}", target: /backup, read_only: true, bind: { create_host_path: false } }
```
- [ ] **Step 5:** Filter `BackupTests/*` → PASS.

### Task 4: Aufbewahrung

**Files:** Modify `deploy/backup/backup.sh`, `deploy/backup/lib.sh`, `BackupTests.cs`.

- [ ] **Step 1: Rote Tests**
```csharp
    [Test]
    public async Task ExpiredBackups_AreDeleted()
    {
        var (stack, folder, environment, name) = await WithBackupAsync();
        var expired = await CraftedBackup.CreateAsync(folder, name, TimeSpan.FromDays(15));
        var kept = await CraftedBackup.CreateAsync(folder, name, TimeSpan.FromDays(13));
        await Task.Delay(1100);

        var result = await stack.OpsAsync(environment, "backup");

        await Assert.That(result.Code).IsEqualTo(0);
        await Assert.That(Backups(folder)).DoesNotContain(expired);
        await Assert.That(Backups(folder)).Contains(kept).And.Contains(name);
        await Assert.That(Backups(folder).Length).IsEqualTo(3);
    }

    [Test]
    public async Task FailedBackup_DeletesNothing()
    {
        var (stack, folder, environment, name) = await WithBackupAsync();
        var expired = await CraftedBackup.CreateAsync(folder, name, TimeSpan.FromDays(40));
        stack.Write("secrets/db_backup_password", "falsches-kennwort");
        try
        {
            await Assert.That((await stack.OpsAsync(environment, "backup")).Code).IsNotEqualTo(0);

            await Assert.That(Backups(folder)).Contains(expired);
        }
        finally { stack.Write("secrets/db_backup_password", stack.BackupPassword); }
    }

    [Test]
    public async Task OtherFiles_AreKept()
    {
        var (stack, folder, environment, name) = await WithBackupAsync();
        var mixed = await CraftedBackup.CreateAsync(folder, name, TimeSpan.FromDays(30));
        File.WriteAllText(Path.Combine(folder, mixed, "notiz.txt"), "bleibt"); // fremde Datei darin
        var other = Directory.CreateDirectory(Path.Combine(folder, "app-backup-20200101T000000Z")).FullName;
        File.WriteAllText(Path.Combine(other, "bild.jpg"), "bleibt");
        SharedFolder.Open(other);
        var loose = Path.Combine(folder, "alt.txt");
        File.WriteAllText(loose, "bleibt");
        File.SetLastWriteTimeUtc(loose, DateTime.UtcNow.AddYears(-1));
        var before = Snapshot(Path.Combine(folder, mixed)) + Snapshot(other);
        await Task.Delay(1100);

        await Assert.That((await stack.OpsAsync(environment, "backup")).Code).IsEqualTo(0);

        await Assert.That(Snapshot(Path.Combine(folder, mixed)) + Snapshot(other)).IsEqualTo(before);
        await Assert.That(File.ReadAllText(loose)).IsEqualTo("bleibt");
    }

    [Test]
    [Arguments("0")]
    [Arguments("-1")]
    [Arguments("1.5")]
    [Arguments("viele")]
    [Arguments("")]
    public async Task InvalidRetention_DeletesAndWritesNothing(string days)
    {
        var (stack, folder, environment, name) = await WithBackupAsync();
        await CraftedBackup.CreateAsync(folder, name, TimeSpan.FromDays(40));
        var before = Snapshot(folder);
        environment["BACKUP_RETENTION_DAYS"] = days;

        var result = await stack.OpsAsync(environment, "backup");

        await Assert.That(result.Code).IsNotEqualTo(0);
        await Assert.That(result.Output).Contains("BACKUP_RETENTION_DAYS");
        await Assert.That(Snapshot(folder)).IsEqualTo(before);
    }
```
- [ ] **Step 2:** → FAIL.
- [ ] **Step 3: Implementierung**

`backup.sh`, direkt nach `source`:
```bash
days=${BACKUP_RETENTION_DAYS-14}
[[ $days =~ ^[1-9][0-9]{0,3}$ ]] || fail "BACKUP_RETENTION_DAYS muss eine ganze Zahl von 1 bis 9999 sein."
```
am Ende:
```bash
# Erst nach der neuen Sicherung aufräumen, und nur, was eindeutig von hier stammt. Die neue bleibt immer.
now=$(date -u +%s)
limit=$((days * 86400))
failed=0
shopt -s nullglob
for path in /backup/app-backup-* /backup/.partial-app-backup-*; do
  base=${path##*/}
  if [[ $base =~ $NAME_PATTERN ]]; then
    stamp=${base#app-backup-}
    [ "$base" != "$name" ] && is_own_backup "$path" "$base" || continue
  elif [[ $base =~ ^\.partial-app-backup-([0-9]{8}T[0-9]{6}Z)\.[A-Za-z0-9]{6}$ ]]; then
    stamp=${BASH_REMATCH[1]} # Rest eines abgebrochenen Laufs
    [ -d "$path" ] && [ ! -L "$path" ] || continue
  else
    continue
  fi
  created_at=$(epoch "$stamp" 2>/dev/null) || continue
  [ $((now - created_at)) -gt "$limit" ] || continue
  if delete_backup "$path" 2>/dev/null; then
    printf 'Abgelaufen und gelöscht: %s\n' "$base"
  else
    printf 'Konnte nicht gelöscht werden: %s\n' "$base"
    failed=1
  fi
done
exit "$failed"
```
`delete_backup` entfernt nur die vier Namen; enthält ein Rest eine fremde Datei, scheitert `rmdir`, und der Lauf meldet es. Damit dabei bei einem Rest nichts halb gelöscht wird, vor dem Löschen eines `.partial`-Ordners prüfen, dass er nur bekannte Namen enthält (`only_known_files`). In `lib.sh`:
```bash
only_known_files() { # ordner
  local entry base
  for entry in "$1"/* "$1"/.[!.]*; do
    [ -e "$entry" ] || continue
    base=${entry##*/}
    case " ${ALL_FILES[*]} " in *" $base "*) ;; *) return 1 ;; esac
    [ -f "$entry" ] && [ ! -L "$entry" ] || return 1
  done
}

is_own_backup() { # ordner name
  has_layout "$1" || return 1
  [ "$(sed -n '1,3p' "$1/manifest")" = "$(printf 'format=1\nname=%s\ncreated=%s' "$2" "${2#app-backup-}")" ]
}
```
und im `.partial`-Zweig `[ -d "$path" ] && [ ! -L "$path" ] && only_known_files "$path" || continue`.
- [ ] **Step 4:** Filter `BackupTests/*` → PASS.

### Task 5: Wiederherstellung prüfen, ohne etwas zu ändern

**Files:** Create `deploy/backup/restore.sh`, `Tests/Deployment/RestoreTests.cs`; Modify `compose.yaml`, `Stack.cs`.

**Interfaces – Produces:** `Stack.CloneAsTarget(string suffix, string subnet)`.

- [ ] **Step 1: Zielumgebung für Tests** (`Stack.cs`)
```csharp
    /// <summary>
    /// Ein leeres Ziel mit den getrennt gesicherten Zertifikaten und Geheimnissen der Quelle und derselben Adresse.
    /// Eingang und Mailserver brauchen dieselben Anschlüsse: vorher die Quelle anhalten.
    /// </summary>
    public Stack CloneAsTarget(string suffix, string subnet) => new($"{TestPrefix}-{suffix}", this, subnet);
```
Dazu ein zweiter privater Konstruktor: übernimmt `Authority`, Kennwörter, Ports, `Mail*`, `WebCertificate`, `KeyCertificate`; legt einen neuen `Folder` an, kopiert alle Dateien aus der Quelle mit denselben Rechten und ersetzt in `.env` den Pfad des Quellordners durch den neuen und die drei Subnetzzeilen durch `subnet`. `DisposeAsync` gibt die `Authority` nur beim Eigentümer frei (Feld `_ownsAuthority`).

Ablauf in den Tests: Die Quelle ist `Stack.Separate("backup", "172.31.201")`, Ziele nutzen `172.31.202` und höher. Der gemeinsame Betrieb bleibt unberührt.

- [ ] **Step 2: Rote Tests**
```csharp
using System.Net;

namespace App.Deployment.Tests;

/// <summary>Prüfungen, die am Ziel nichts ändern dürfen: Dafür genügt ein leeres Ziel ohne API und Eingang.</summary>
[NotInParallel]
public class RestoreRejectionTests
{
    private static async Task<(Stack Target, string Folder, Dictionary<string, string> Environment, string Name)> ArrangeAsync()
    {
        var (source, folder, environment) = await BackupTests.ArrangeAsync();
        await Assert.That((await source.OpsAsync(environment, "backup")).Code).IsEqualTo(0);
        var target = source.CloneAsTarget("reject", "172.31.202");
        await target.DownAsync();
        return (target, folder, environment, BackupTests.Backups(folder).Single());
    }

    /// <summary>Relationen in der Datenbank und Dateien im Schlüssel-Volume.</summary>
    internal static async Task<string> TargetStateAsync(Stack target)
    {
        var relations = await DatabaseTests.AdminSqlAsync(target, "SELECT count(*) FROM pg_class c JOIN pg_namespace n "
            + "ON n.oid = c.relnamespace WHERE n.nspname NOT IN ('pg_catalog','information_schema','pg_toast')");
        var keys = await target.RequireAsync("run", "--rm", "--no-deps", "-T", "--entrypoint", "sh", "api",
            "-c", "echo \"anzahl=$(ls -A /var/lib/app/keys | wc -l)=\"");
        return $"{relations}/{System.Text.RegularExpressions.Regex.Match(keys, "anzahl=\\s*(\\d+)=").Groups[1].Value}";
    }

    private static async Task RejectsAsync(Stack target, Dictionary<string, string> environment, string name, string reason)
    {
        try
        {
            var result = await target.OpsAsync(environment, "restore", name, "--confirm");

            await Assert.That(result.Code).IsNotEqualTo(0);
            await Assert.That(result.Output).Contains(reason);
            await Assert.That(result.Output).DoesNotContain(BackupKeys.Passphrase).And.DoesNotContain(target.OwnerPassword);
            await Assert.That(await TargetStateAsync(target)).IsEqualTo("0/0");
        }
        finally { await target.DisposeAsync(); }
    }

    [Test]
    [Arguments("foreign-sign.key")]
    [Arguments("-")]
    public async Task ForeignBackup_IsRejected(string signingKey)
    {
        var (target, folder, environment, name) = await ArrangeAsync();
        await Task.Delay(1100);
        var crafted = await CraftedBackup.CreateAsync(folder, name, TimeSpan.Zero, signingKey);

        await RejectsAsync(target, environment, crafted, signingKey == "-" ? "unvollständig" : "Signatur");
    }

    [Test]
    [Arguments("append")]
    [Arguments("truncate")]
    public async Task AlteredBackup_IsRejected(string change)
    {
        var (target, folder, environment, name) = await ArrangeAsync();
        var file = Path.Combine(folder, name, "db.dump.gpg");
        // Die Dateien gehören dem Benutzer des Containers; der Test ersetzt sie durch eine veränderte Kopie.
        var content = await File.ReadAllBytesAsync(file);
        File.Delete(file);
        await File.WriteAllBytesAsync(file, change == "append" ? [.. content, 1] : content[..(content.Length / 2)]);

        await RejectsAsync(target, environment, name, "verändert");
    }

    [Test]
    public async Task WrongDecryptionKey_IsRejected()
    {
        var (target, _, environment, name) = await ArrangeAsync();
        target.Write("restore/restore_decryption.key", await File.ReadAllTextAsync(await BackupKeys.PathAsync("foreign-enc.key")));
        target.Write("restore/restore_passphrase", "");

        await RejectsAsync(target, environment, name, "lässt sich nicht entschlüsseln");
    }

    [Test]
    public async Task WithoutConfirmation_OnlyTheTimeIsShown()
    {
        var (target, _, environment, name) = await ArrangeAsync();
        try
        {
            var result = await target.OpsAsync(environment, "restore", name);

            await Assert.That(result.Code).IsEqualTo(0);
            await Assert.That(result.Output).Contains("Sicherung vom").And.Contains("Noch nichts geändert");
            await Assert.That(await TargetStateAsync(target)).IsEqualTo("0/0");
        }
        finally { await target.DisposeAsync(); }
    }

    [Test]
    public async Task NameOutsideThePattern_IsRejected()
    {
        var (target, _, environment, _) = await ArrangeAsync();

        await RejectsAsync(target, environment, "../etc", "kein Name einer Sicherung");
    }
}
```
- [ ] **Step 3:** Filter `RestoreRejectionTests/*` → FAIL (`no such service: restore`).

- [ ] **Step 4: Implementierung** – `restore.sh` bis vor die Änderungen, `compose.yaml`:
```yaml
  restore:
    <<: *backup
    entrypoint: [bash, /opt/backup/restore.sh]
    environment:
      PGHOST: db
      PGDATABASE: appdb
      PGUSER: app_owner
      PGSSLMODE: verify-full
      PGSSLROOTCERT: /run/secrets/db-ca.crt
      PGCONNECT_TIMEOUT: "10"
    secrets: [db_owner_password, db-ca.crt, restore_decryption.key, restore_passphrase, restore_signing.pub]
    volumes:
      - ./backup:/opt/backup:ro
      - keys:/keys
      - { type: bind, source: "${BACKUP_DIR:-./no-backup-dir}", target: /backup, read_only: true, bind: { create_host_path: false } }
      # Arbeitskopie der verschlüsselten Dateien; verschwindet mit "run --rm".
      - /var/tmp
    networks: [data]
```
Secrets `restore_decryption.key`, `restore_passphrase`, `restore_signing.pub`: `{ file: "${RESTORE_DIR:-./no-restore}/<Name>" }`.

`deploy/backup/restore.sh`:
```bash
#!/usr/bin/env bash
# Stellt eine Sicherung in eine leere Umgebung wieder her. Ohne --confirm wird nur geprüft.
set -uo pipefail
source /opt/backup/lib.sh

name=${1:-}
confirm=${2:-}
[[ $name =~ $NAME_PATTERN ]] || fail "Das ist kein Name einer Sicherung (app-backup-JJJJMMTTThhmmssZ)."
[ -z "$confirm" ] || [ "$confirm" = "--confirm" ] || fail "Unbekannte Angabe. Erlaubt ist nur --confirm."
[ -d "/backup/$name" ] && [ ! -L "/backup/$name" ] || fail "Die Sicherung $name gibt es nicht."
has_layout "/backup/$name" || fail "Die Sicherung wird abgelehnt: unvollständig oder mit fremden Dateien."

# Erst kopieren, dann die Kopie prüfen und verwenden: So lässt sich nach der Prüfung nichts austauschen.
work=$(mktemp -d /var/tmp/restore.XXXXXX) || fail "Kein Arbeitsverzeichnis."
trap 'delete_backup "$work"' EXIT
for file in "${ALL_FILES[@]}"; do
  cp -P -- "/backup/$name/$file" "$work/$file" || fail "Die Sicherung ist nicht lesbar."
done
verify_backup "$work" "$name" /run/secrets/restore_signing.pub || fail "Die Sicherung wird abgelehnt: $REASON."

use_keyring || fail "Kein Arbeitsverzeichnis für GnuPG."
gpgq --import /run/secrets/restore_decryption.key || fail "restore_decryption.key ist unbrauchbar."
unlock=()
[ -s /run/secrets/restore_passphrase ] && unlock=(--pinentry-mode loopback --passphrase-file /run/secrets/restore_passphrase)
decrypt() { gpgq ${unlock[@]+"${unlock[@]}"} --decrypt "$work/$1"; }
# Vollständiger Probelauf, bevor am Ziel irgendetwas geschieht.
for file in "${FILES[@]}"; do
  decrypt "$file" >/dev/null || fail "Die Sicherung lässt sich nicht entschlüsseln (Schlüssel und Passwort prüfen)."
done

age=$(($(date -u +%s) - $(epoch "$CREATED")))
printf 'Sicherung vom %s (UTC), Alter %s Stunden. Herkunft und Unversehrtheit sind geprüft.\n' \
  "$(date -u -d "@$(epoch "$CREATED")" '+%Y-%m-%d %H:%M:%S')" $((age / 3600))

PGPASSWORD=$(cat /run/secrets/db_owner_password)
export PGPASSWORD
relations=$(psql -X -tA -c "SELECT count(*) FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace
  WHERE n.nspname NOT IN ('pg_catalog','information_schema','pg_toast')" 2>/dev/null) \
  || fail "Die Datenbank des Ziels ist nicht erreichbar."
[ "$relations" = "0" ] || fail "Abgelehnt: Die Datenbank des Ziels ist nicht leer. Nichts wurde geändert."
[ -z "$(ls -A /keys)" ] || fail "Abgelehnt: Das Ziel enthält schon Schlüssel der Anwendung. Nichts wurde geändert."

if [ "$confirm" != "--confirm" ]; then
  echo "Noch nichts geändert. Prüfen Sie den Zeitpunkt und wiederholen Sie den Befehl mit --confirm."
  exit 0
fi
fail "Wiederherstellung folgt in Task 6."
```
- [ ] **Step 5:** Filter `RestoreRejectionTests/*` → PASS. Scheitert `/var/tmp` an Rechten: Haltepunkt.

### Task 6: Wiederherstellen, zurücksetzen, Startsperre

**Files:** Create `src/Infrastructure/Database/RestoreState.cs`, `RestoreCheck.cs`, `Tests/Deployment/BrowserSession.cs`; Modify `restore.sh`, `Commands.cs`, `DependencyInjection.cs`, `Tests/Api.Tests/ProductionDefaults.cs`, `BrowserTests.cs`, `RestoreTests.cs`.

**Interfaces – Produces:** `RestorePhase { None, Incomplete, ResetPending }`, `RestoreState.IsPendingAsync/ReadAsync/CompleteAsync`; Tabelle `app_restore(state text)` mit `incomplete` oder `reset-pending`.

- [ ] **Step 1:** Die private Klasse `Session` aus `BrowserTests.cs` unverändert als `internal sealed class BrowserSession` nach `BrowserSession.cs` verschieben, ebenso `Button`, `Field`, `SignInAsync`, `AddVirtualAuthenticatorAsync` als `internal static`. `dotnet test --project Tests/Deployment -- --treenode-filter "/*/*/BrowserTests/*"` → PASS.

- [ ] **Step 2: Rote Tests** (an `RestoreTests.cs` anfügen). Ein gemeinsamer Aufbau: Quelle füllen, sichern, anhalten, Ziel wiederherstellen und starten.
```csharp
/// <summary>Einmal sichern und wiederherstellen; jedes Scenario prüft einen Teil des Ergebnisses.</summary>
public sealed class RestoredWorld
{
    public const string Address = "restore-2fa@example.test";
    public const string PasskeyAddress = "restore-passkey@example.test";
    public const string ResetAddress = "restore-reset@example.test";
    public const string OpenAddress = "restore-offen@example.test";

    public required Stack Source { get; init; }
    public required Stack Target { get; init; }
    public required string Folder { get; init; }
    public required string Name { get; init; }
    public required Dictionary<string, string> Environment { get; init; }
    public required Visitor OldSession { get; init; }
    public required (string AccountId, string Token) OldResetLink { get; init; }
    public required string TwoFactorKey { get; init; }
    public required long UsedWindow { get; init; }
    internal required BrowserSession Browser { get; init; }
    public required string AuditCount { get; init; }

    private static readonly Lazy<Task<RestoredWorld>> Shared = new(CreateAsync);
    public static Task<RestoredWorld> GetAsync() => Shared.Value;

    private static async Task<RestoredWorld> CreateAsync()
    {
        await Stack.GetAsync(); // die Images sind gebaut
        var source = Stack.Separate("backup", "172.31.201");
        await BackupKeys.EnsureAsync(source);
        await source.DownAsync();
        await source.UpAsync();

        // Konto mit 2FA, angemeldet: Diese Sitzung gilt beim Sichern.
        var oldSession = new Visitor(source);
        await oldSession.CreateAccountAsync(Address);
        (await oldSession.SignInAsync(Address)).EnsureSuccessStatusCode();
        var setup = await Visitor.JsonAsync(await oldSession.PostAsync("/api/auth/two-factor/setup", new { }));
        var key = setup.GetProperty("sharedKey").GetString()!;
        var used = App.Specs.Support.Totp.Window();
        (await oldSession.PostAsync("/api/auth/two-factor/enable", new { code = App.Specs.Support.Totp.CodeAt(key, used) }))
            .EnsureSuccessStatusCode();
        await Assert.That((await oldSession.GetAsync("/api/auth/me")).StatusCode).IsEqualTo(HttpStatusCode.OK);

        // Konto mit Passkey, angelegt im Browser.
        using (var visitor = new Visitor(source)) await visitor.CreateAccountAsync(PasskeyAddress);
        var browser = await BrowserSession.StartAsync(source);
        await BrowserSession.AddVirtualAuthenticatorAsync(browser);
        await browser.Context.AddInitScriptAsync(
            "if (window.PublicKeyCredential) PublicKeyCredential.isConditionalMediationAvailable = async () => false;");
        await BrowserSession.SignInAsync(browser.Page, PasskeyAddress);
        await BrowserSession.Button(browser.Page, "Passkey hinzufügen").ClickAsync();
        await Microsoft.Playwright.Assertions.Expect(browser.Page.GetByText("Passkey 1").First).ToBeVisibleAsync();
        await BrowserSession.Button(browser.Page, "Abmelden").ClickAsync();

        // Ein versendeter Link, dann je eine gescheiterte und eine offene Nachricht.
        using var other = new Visitor(source);
        await other.CreateAccountAsync(ResetAddress);
        (await other.PostAsync("/api/auth/forgot-password", new { email = ResetAddress })).EnsureSuccessStatusCode();
        var link = await source.Mail.LinkAsync(ResetAddress, "/reset-password");
        await other.RegisterAsync($"restore-{Guid.NewGuid():N}@abgelehnt.test");
        await EventuallyAsync(source, "SELECT count(*) FROM wolverine_dead_letters", "1");
        await source.StopMailAsync();
        await other.RegisterAsync(OpenAddress);
        await EventuallyAsync(source,
            "SELECT count(*) FROM wolverine_incoming_envelopes WHERE status <> 'Handled' AND attempts >= 1", "1");
        await DatabaseTests.AdminSqlAsync(source,
            "INSERT INTO \"AdminAudit\"(\"TargetId\",\"Action\",\"At\") VALUES ('vor-der-sicherung','Test',now())");
        var audit = await DatabaseTests.AdminSqlAsync(source, "SELECT count(*) FROM \"AdminAudit\"");

        var folder = SharedFolder.Create("app-backups-");
        var environment = new Dictionary<string, string> { ["BACKUP_DIR"] = folder };
        var backup = await source.OpsAsync(environment, "backup");
        if (backup.Code != 0) throw new InvalidOperationException(backup.Output);
        await source.RequireAsync("stop"); // Anschlüsse frei; die Daten der Quelle bleiben liegen

        var target = source.CloneAsTarget("restored", "172.31.203");
        await target.DownAsync();
        var name = BackupTests.Backups(folder).Single();
        var restore = await target.OpsAsync(environment, "restore", name, "--confirm");
        if (restore.Code != 0) throw new InvalidOperationException(restore.Output);
        await target.UpAsync();
        return new()
        {
            Source = source, Target = target, Folder = folder, Name = name, Environment = environment,
            OldSession = oldSession, OldResetLink = link, TwoFactorKey = key, UsedWindow = used,
            Browser = browser, AuditCount = audit,
        };
    }

    private static async Task EventuallyAsync(Stack stack, string sql, string expected)
    {
        var deadline = DateTime.UtcNow.AddMinutes(3);
        while (await DatabaseTests.AdminSqlAsync(stack, sql) != expected)
        {
            if (DateTime.UtcNow > deadline) throw new TimeoutException(sql);
            await Task.Delay(2000);
        }
    }

    [After(TestSession)]
    public static async Task CleanUpAsync()
    {
        if (!Shared.IsValueCreated || !Shared.Value.IsCompletedSuccessfully) return;
        var world = await Shared.Value;
        await world.Browser.DisposeAsync();
        world.OldSession.Dispose();
        await world.Target.DisposeAsync();
        await world.Source.DisposeAsync();
    }
}

[NotInParallel]
public class RestoreTests
{
    // Was nach dem Start versendet würde, liegt im Postfach, auch wenn dieser Test erst später läuft.
    [Test]
    public async Task StoredMails_AreNotSentAfterTheRestore()
    {
        var world = await RestoredWorld.GetAsync();

        var arrived = await world.Target.Mail.ReceivesAsync(RestoredWorld.OpenAddress, TimeSpan.FromSeconds(45));
        var check = await world.Target.DeliveryAsync("delivery-check");

        await Assert.That(arrived).IsFalse();
        await Assert.That(check.Code).IsEqualTo(0);
        await Assert.That(await DatabaseTests.AdminSqlAsync(world.Target,
            "SELECT (SELECT count(*) FROM wolverine_dead_letters) + (SELECT count(*) FROM wolverine_incoming_envelopes "
            + "WHERE status <> 'Handled') + (SELECT count(*) FROM \"FailedRegistrations\")")).IsEqualTo("0");
    }

    [Test]
    public async Task OldSession_IsNotSignedInAfterTheRestore()
    {
        var world = await RestoredWorld.GetAsync();

        var me = await world.OldSession.GetAsync("/api/auth/me");

        await Assert.That(me.StatusCode).IsEqualTo(HttpStatusCode.Unauthorized);
    }

    // Ein gerade erst ausgestelltes Cookie ist der ungünstigste Fall: Identity prüft es erst nach dem Intervall.
    [Test]
    public async Task SessionSignedInJustBeforeTheRestore_IsNotAccepted()
    {
        var (source, folder, environment) = await BackupTests.ArrangeAsync();
        var target = source.CloneAsTarget("fresh", "172.31.207");
        var address = Visitor.NewAddress();
        using var visitor = new Visitor(source);
        await visitor.CreateAccountAsync(address);
        try
        {
            await target.DownAsync();
            await Assert.That((await source.OpsAsync(environment, "backup")).Code).IsEqualTo(0);
            var name = BackupTests.Backups(folder).Single();
            await Assert.That((await target.OpsAsync(environment, "restore", name, "--confirm")).Code).IsEqualTo(0);
            (await visitor.SignInAsync(address)).EnsureSuccessStatusCode(); // an der noch laufenden Quelle
            var signedIn = DateTime.UtcNow;
            await source.RequireAsync("stop", "web", "api", "mail", "crl", "plainmail", "revokedmail");
            await target.UpAsync();

            var me = await visitor.GetAsync("/api/auth/me");

            await Assert.That(me.StatusCode).IsEqualTo(HttpStatusCode.Unauthorized);
            await Assert.That(DateTime.UtcNow - signedIn).IsGreaterThan(TimeSpan.FromSeconds(60));
        }
        finally
        {
            await target.DisposeAsync();
            await source.UpAsync(); // der gemeinsame Betrieb für die übrigen Tests
        }
    }

    [Test]
    public async Task OldResetLink_IsRejectedAfterTheRestore()
    {
        var world = await RestoredWorld.GetAsync();
        using var visitor = new Visitor(world.Target);

        var reset = await visitor.PostAsync("/api/auth/reset-password", new
        {
            accountId = world.OldResetLink.AccountId, token = world.OldResetLink.Token, password = "ein-anderes-passwort",
        });

        await Assert.That(reset.StatusCode).IsEqualTo(HttpStatusCode.BadRequest);
    }

    [Test]
    public async Task SignIn_WithTheSameSecondFactor_Works()
    {
        var world = await RestoredWorld.GetAsync();
        using var visitor = new Visitor(world.Target);

        var first = await Visitor.JsonAsync(await visitor.SignInAsync(RestoredWorld.Address));
        var next = Math.Max(world.UsedWindow + 1, App.Specs.Support.Totp.Window());
        while (next > App.Specs.Support.Totp.Window() + 1) await Task.Delay(1000);
        var second = await visitor.PostAsync("/api/auth/login/two-factor",
            new { code = App.Specs.Support.Totp.CodeAt(world.TwoFactorKey, next) });

        await Assert.That(first.GetProperty("twoFactorRequired").GetBoolean()).IsTrue();
        await Assert.That(second.StatusCode).IsEqualTo(HttpStatusCode.NoContent);
    }

    [Test]
    public async Task SignIn_WithThePasskey_Works()
    {
        var world = await RestoredWorld.GetAsync();
        var page = world.Browser.Page;
        await world.Browser.Context.ClearCookiesAsync();

        await page.GotoAsync("/login");
        await BrowserSession.Button(page, "Mit Passkey anmelden").ClickAsync();

        await Microsoft.Playwright.Assertions.Expect(BrowserSession.Button(page, "Abmelden")).ToBeVisibleAsync();
    }

    [Test]
    public async Task RestoredRights_AreRestricted()
    {
        var world = await RestoredWorld.GetAsync();
        var (user, password) = await DatabaseTests.ApiAccountAsync(world.Target);

        foreach (var sql in new[] { "CREATE TABLE boese(a int)", "UPDATE \"AdminAudit\" SET \"Action\"='weg'",
            "DELETE FROM \"AdminAudit\"", "SELECT * FROM \"__EFMigrationsHistory\"" })
        {
            var result = await DatabaseTests.SqlAsync(world.Target, user, password, sql);
            await Assert.That(result.Output).Contains("permission denied");
        }
        await Assert.That(await DatabaseTests.AdminSqlAsync(world.Target, "SELECT count(*) FROM \"AdminAudit\""))
            .IsEqualTo(world.AuditCount);
        await Assert.That(await DatabaseTests.AdminSqlAsync(world.Target, "SELECT to_regclass('public.app_restore') IS NULL"))
            .IsEqualTo("t");
        var logs = (await world.Target.ComposeAsync(["logs", "--no-color", "api"])).Output;
        await Assert.That(logs).DoesNotContain("permission denied");
        // Und das Ziel lässt sich selbst wieder sichern.
        var folder = SharedFolder.Create("app-backups-");
        await Assert.That((await world.Target.OpsAsync(new Dictionary<string, string> { ["BACKUP_DIR"] = folder }, "backup")).Code)
            .IsEqualTo(0);
    }

    [Test]
    public async Task TargetWithData_IsRejected_AndUnchanged()
    {
        var world = await RestoredWorld.GetAsync();
        const string state = "SELECT (SELECT count(*) FROM \"AspNetUsers\") || '/' || "
            + "(SELECT string_agg(\"SecurityStamp\", ',' ORDER BY \"Id\") FROM \"AspNetUsers\")";
        var before = await DatabaseTests.AdminSqlAsync(world.Target, state);

        var result = await world.Target.OpsAsync(world.Environment, "restore", world.Name, "--confirm");

        await Assert.That(result.Code).IsNotEqualTo(0);
        await Assert.That(result.Output).Contains("nicht leer");
        await Assert.That(await DatabaseTests.AdminSqlAsync(world.Target, state)).IsEqualTo(before);
    }
}

[NotInParallel]
public class AbortedRestoreTests
{
    private static async Task<(Stack Target, Dictionary<string, string> Environment, string Name)> ArrangeAsync(
        string suffix, string subnet, bool broken)
    {
        var (source, folder, environment) = await BackupTests.ArrangeAsync();
        await Assert.That((await source.OpsAsync(environment, "backup")).Code).IsEqualTo(0);
        var name = BackupTests.Backups(folder).Single();
        if (broken)
        {
            await Task.Delay(1100);
            // Gültig signiert und entschlüsselbar, aber kein Datenbankabzug: scheitert erst nach Beginn.
            name = await CraftedBackup.CreateAsync(folder, name, TimeSpan.Zero, brokenDatabase: true);
        }
        var target = source.CloneAsTarget(suffix, subnet);
        await target.DownAsync();
        return (target, environment, name);
    }

    [Test]
    public async Task AbortedRestore_KeepsTheApplicationStopped()
    {
        var (target, environment, name) = await ArrangeAsync("abort", "172.31.204", broken: true);
        try
        {
            var restore = await target.OpsAsync(environment, "restore", name, "--confirm");
            var up = await target.ComposeAsync(["up", "-d", "--wait", "api"]);

            await Assert.That(restore.Code).IsNotEqualTo(0);
            await Assert.That(up.Code).IsNotEqualTo(0);
            var logs = (await target.ComposeAsync(["logs", "--no-color", "migrate"])).Output;
            await Assert.That(logs).Contains("Wiederherstellung ist unvollständig");
            // Ein zweiter Versuch in dasselbe Ziel wird abgelehnt.
            var again = await target.OpsAsync(environment, "restore", name, "--confirm");
            await Assert.That(again.Output).Contains("nicht leer");
        }
        finally { await target.DisposeAsync(); }
    }

    // Auch ohne den Schemaschritt nimmt die API keinen noch nicht zurückgesetzten Stand an.
    [Test]
    public async Task PendingRestore_KeepsTheApiStopped_WithoutTheSchemaStep()
    {
        var (target, environment, name) = await ArrangeAsync("pending", "172.31.205", broken: false);
        try
        {
            await Assert.That((await target.OpsAsync(environment, "restore", name, "--confirm")).Code).IsEqualTo(0);

            var up = await target.ComposeAsync(["up", "-d", "--wait", "--wait-timeout", "60", "--no-deps", "api"]);

            await Assert.That(up.Code).IsNotEqualTo(0);
            var logs = (await target.ComposeAsync(["logs", "--no-color", "api"])).Output;
            await Assert.That(logs).Contains("Eine Wiederherstellung ist nicht abgeschlossen");
        }
        finally { await target.DisposeAsync(); }
    }

    [Test]
    public async Task TargetWithKeysOnly_IsRejected()
    {
        var (target, environment, name) = await ArrangeAsync("keys", "172.31.206", broken: false);
        try
        {
            await target.RequireAsync("run", "--rm", "--no-deps", "-T", "--entrypoint", "sh", "api",
                "-c", "echo vorhanden > /var/lib/app/keys/key-vorhanden.xml");

            var result = await target.OpsAsync(environment, "restore", name, "--confirm");

            await Assert.That(result.Code).IsNotEqualTo(0);
            await Assert.That(result.Output).Contains("enthält schon Schlüssel");
            await Assert.That(await RestoreRejectionTests.TargetStateAsync(target)).IsEqualTo("0/1");
        }
        finally { await target.DisposeAsync(); }
    }
}
```
Hinweis: `AbortedRestoreTests` und `RestoreRejectionTests` sichern aus dem gemeinsamen Betrieb. Dessen Schlüssel passen zum Zertifikat des Klons.

- [ ] **Step 3:** Filter `RestoreTests/*` und `AbortedRestoreTests/*` → FAIL (`Wiederherstellung folgt in Task 6`).

- [ ] **Step 4: Implementierung**

`restore.sh`: die letzte Zeile ersetzen durch
```bash
# Ab hier ändert sich das Ziel. Die Markierung verhindert den Start, bis alles da und zurückgesetzt ist.
psql -X -q -v ON_ERROR_STOP=1 -c "CREATE TABLE app_restore(state text NOT NULL);
  INSERT INTO app_restore VALUES ('incomplete')" >/dev/null 2>&1 || fail "Die Wiederherstellung konnte nicht beginnen."
broken="Die Wiederherstellung ist gescheitert. Das Ziel ist unbrauchbar und muss neu angelegt werden."
decrypt keys.tar.gpg | tar -C /keys -xf - --no-same-owner --no-overwrite-dir 2>/dev/null || fail "$broken"
# Alles oder nichts. Fehlertexte können Datenwerte enthalten und werden nicht ausgegeben.
decrypt db.dump.gpg | pg_restore --single-transaction --exit-on-error --no-owner --no-privileges -d "$PGDATABASE" 2>/dev/null \
  || fail "$broken"
psql -X -q -v ON_ERROR_STOP=1 -c "UPDATE app_restore SET state = 'reset-pending'" >/dev/null 2>&1 || fail "$broken"
echo "Wiederhergestellt. Jetzt die Anwendung mit dem Startbefehl starten."
echo "Der Schemaschritt macht dabei alle Sitzungen und Links ungültig und verwirft gespeicherte Nachrichten."
```
`src/Infrastructure/Database/RestoreState.cs`:
```csharp
using App.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;

namespace App.Infrastructure.Database;

public enum RestorePhase { None, Incomplete, ResetPending }

/// <summary>Die Markierung, die deploy/backup/restore.sh in der Datenbank hinterlässt.</summary>
public static class RestoreState
{
    public static Task<bool> IsPendingAsync(AppDbContext database, CancellationToken cancellationToken = default) =>
        database.Database.SqlQueryRaw<bool>("SELECT to_regclass('public.app_restore') IS NOT NULL AS \"Value\"")
            .SingleAsync(cancellationToken);

    public static async Task<RestorePhase> ReadAsync(AppDbContext database)
    {
        if (!await IsPendingAsync(database)) return RestorePhase.None;
        var states = await database.Database.SqlQueryRaw<string>("SELECT state AS \"Value\" FROM app_restore").ToListAsync();
        // Alles Unerwartete gilt als unvollständig.
        return states is ["reset-pending"] ? RestorePhase.ResetPending : RestorePhase.Incomplete;
    }

    /// <summary>
    /// Länger als das größte erlaubte Prüfintervall der Sitzungen (1 Minute). Jüngere Cookies prüft Identity nicht
    /// gegen den Security Stamp. Bewusst nicht einstellbar.
    /// </summary>
    public static readonly TimeSpan SessionCheckDelay = TimeSpan.FromSeconds(61);

    /// <summary>
    /// Der wiederhergestellte Stand ist alt: Sitzungen, gemerkte Geräte und Links verfallen (neuer Security Stamp),
    /// gespeicherte Nachrichten werden nicht erneut versendet. In einer Transaktion mit dem Entfernen der Markierung.
    /// </summary>
    public static async Task CompleteAsync(AppDbContext database)
    {
        await using var transaction = await database.Database.BeginTransactionAsync();
        foreach (var statement in new[]
        {
            "UPDATE \"AspNetUsers\" SET \"SecurityStamp\" = upper(replace(gen_random_uuid()::text, '-', ''))",
            "DELETE FROM wolverine_incoming_envelopes",
            "DELETE FROM wolverine_outgoing_envelopes",
            "DELETE FROM wolverine_dead_letters",
            "DELETE FROM wolverine_control_queue",
            "DELETE FROM \"FailedRegistrations\"",
            "DROP TABLE app_restore",
        })
            await database.Database.ExecuteSqlRawAsync(statement);
        await transaction.CommitAsync();
    }
}
```
`src/Infrastructure/Database/RestoreCheck.cs`:
```csharp
using App.Infrastructure.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace App.Infrastructure.Database;

/// <summary>Vor allen anderen Diensten: Ein noch nicht zurückgesetzter Stand nimmt keine Anfragen an.</summary>
public sealed class RestoreCheck(IServiceScopeFactory scopes) : IHostedLifecycleService
{
    public async Task StartingAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var database = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        if (await RestoreState.IsPendingAsync(database, cancellationToken))
            throw new InvalidOperationException(
                "Eine Wiederherstellung ist nicht abgeschlossen. Den Startbefehl ausführen (Schemaschritt).");
    }

    public Task StartAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    public Task StartedAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    public Task StoppingAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    public Task StoppedAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
```
`DependencyInjection.AddInfrastructure`, im Block mit Connection String:
```csharp
            if (!builder.Environment.IsDevelopment()) builder.Services.AddHostedService<RestoreCheck>();
```
`Tests/Api.Tests/ProductionDefaults.UseProductionSettings` (ohne Datenbank, kein Schalter im Produkt):
```csharp
        builder.ConfigureTestServices(services =>
        {
            services.DisableAllWolverineMessagePersistence();
            foreach (var check in services.Where(s => s.ImplementationType == typeof(RestoreCheck)).ToList())
                services.Remove(check);
        });
```
`Commands.MigrateAsync`: vor `MigrateAsync()`:
```csharp
            if (await RestoreState.ReadAsync(database) == RestorePhase.Incomplete)
            {
                await output.WriteLineAsync("Schema konnte nicht aktualisiert werden: Die Wiederherstellung ist "
                    + "unvollständig. Das Ziel neu anlegen und erneut wiederherstellen.");
                return 1;
            }
```
nach den Rechten, vor „Schema ist aktuell.“:
```csharp
            if (await RestoreState.ReadAsync(database) == RestorePhase.ResetPending)
            {
                await output.WriteLineAsync("Wiederhergestellter Stand: wartet eine Minute, bis alte Sitzungen geprüft werden.");
                await Task.Delay(RestoreState.SessionCheckDelay);
                await RestoreState.CompleteAsync(database);
                await output.WriteLineAsync("Wiederhergestellter Stand: Anmeldungen und gespeicherte Nachrichten zurückgesetzt.");
            }
```
Bei nicht erreichbarer Datenbank bleibt das Verhalten (Ausnahme → `Describe`), die vorhandenen Tests in `OperationsTests` prüfen das.

- [ ] **Step 5:** `dotnet test --solution App.slnx` (Spec-Abdeckung noch rot, sonst grün) und die Filter `RestoreTests/*`, `AbortedRestoreTests/*`, `RestoreRejectionTests/*` → PASS. Scheitert die API mit wiederhergestellten Schlüsseln: `superpowers:systematic-debugging`, nicht raten.

### Task 7: Gegenproben
Jede Änderung einzeln an einer Kopie sichern, Test laufen lassen, **rot** erwarten, Datei mit `cp` ohne `-p` zurücksetzen und `touch`. Bleibt ein Test grün: Test verbessern.

| # | Schutz entfernen | Muss rot werden |
|---|---|---|
| a | in `verify_backup` Signaturprüfung überspringen | `ForeignBackup_IsRejected` |
| b | Vergleich mit `manifest_text` entfernen | `AlteredBackup_IsRejected`, `UntrustedLatestBackup(damaged)` |
| c | Namensvergleich mit `CREATED` entfernen | `UntrustedLatestBackup(renamed)` |
| d | Probe-Entschlüsseln entfernen | `WrongDecryptionKey_IsRejected` |
| e | Prüfung „Datenbank leer“ entfernen | `TargetWithData_IsRejected_AndUnchanged` |
| f | Prüfung „keine Schlüssel“ entfernen | `TargetWithKeysOnly_IsRejected` |
| g | Ablehnung bei `Incomplete` in `MigrateAsync` entfernen **und** `RestoreCheck` abmelden | `AbortedRestore_KeepsTheApplicationStopped` |
| h | nur `RestoreCheck` abmelden | `PendingRestore_KeepsTheApiStopped_WithoutTheSchemaStep` |
| i | `UPDATE … SecurityStamp` entfernen | `OldSession_…`, `OldResetLink_…` |
| j | die `DELETE FROM wolverine_*` entfernen | `StoredMails_AreNotSentAfterTheRestore` |
| k | `PGUSER: app_owner` beim Dienst `backup` mit passendem Secret | `BackupAccount_CanOnlyRead` |
| l | `is_own_backup` durch `true` ersetzen | `OtherFiles_AreKept` |
| m | Aufräumen vor die Sicherung ziehen | `FailedBackup_DeletesNothing` |
| n | Alter aus `stat -c %Y manifest` statt `CREATED` | `OldBackup_FailsTheCheck_…` |
| o | Zukunftsprüfung entfernen | `UntrustedLatestBackup(future)` |
| p | in `ops.sh` die Ergebniszeile nicht prüfen | `MissingFolder_MakesTheCheckImpossible` |
| q | `Task.Delay(RestoreState.SessionCheckDelay)` entfernen | `SessionSignedInJustBeforeTheRestore_IsNotAccepted` (bleibt er grün, weil der Start selbst schon über eine Minute dauert: Aufbau so ändern, dass das Cookie beim Zugriff nachweislich jünger als 60 s ist) |

- [ ] Alle 17 belegt; Ergebnisse in diesem Plan festhalten.

### Task 8: Dokumentation, Gesamtlauf, Commits

- [ ] **Step 1:** `Tests/spec-coverage.md`, 25 Zeilen:

| Scenario | Datei (`Tests/Deployment/…`) | Test |
|---|---|---|
| Sicherung im laufenden Betrieb | BackupTests.cs | `Backup_RunsWhileTheApplicationServes` |
| Das Konto der Sicherung kann nur lesen | BackupTests.cs | `BackupAccount_CanOnlyRead` |
| Sicherung verrät ihren Inhalt nicht | BackupTests.cs | `Backup_RevealsNothing` |
| Sicherung scheitert | BackupTests.cs | `FailedBackup_LeavesEarlierOnes` |
| Schlüsselangaben für die Sicherung fehlen | BackupTests.cs | `UnusableKeys_WriteNothing` |
| Fremde Sicherung wird abgelehnt | RestoreTests.cs | `ForeignBackup_IsRejected` |
| Veränderte Sicherung wird abgelehnt | RestoreTests.cs | `AlteredBackup_IsRejected` |
| Falscher privater Schlüssel | RestoreTests.cs | `WrongDecryptionKey_IsRejected` |
| Anmeldung nach der Wiederherstellung | RestoreTests.cs | `SignIn_WithTheSameSecondFactor_Works` |
| Passkey nach der Wiederherstellung | RestoreTests.cs | `SignIn_WithThePasskey_Works` |
| Eingeschränkte Rechte nach der Wiederherstellung | RestoreTests.cs | `RestoredRights_AreRestricted` |
| Ziel enthält schon Daten | RestoreTests.cs | `TargetWithData_IsRejected_AndUnchanged` |
| Wiederherstellung bricht ab | RestoreTests.cs | `AbortedRestore_KeepsTheApplicationStopped` |
| Alte Sitzung nach der Wiederherstellung | RestoreTests.cs | `OldSession_IsNotSignedInAfterTheRestore` |
| Alter Link nach der Wiederherstellung | RestoreTests.cs | `OldResetLink_IsRejectedAfterTheRestore` |
| Gesicherte Nachrichten werden nicht versendet | RestoreTests.cs | `StoredMails_AreNotSentAfterTheRestore` |
| Abgelaufene Sicherungen werden gelöscht | BackupTests.cs | `ExpiredBackups_AreDeleted` |
| Kein Aufräumen nach einem Fehlschlag | BackupTests.cs | `FailedBackup_DeletesNothing` |
| Andere Dateien bleiben erhalten | BackupTests.cs | `OtherFiles_AreKept` |
| Unzulässige Aufbewahrungsfrist | BackupTests.cs | `InvalidRetention_DeletesAndWritesNothing` |
| Aktuelle Sicherung vorhanden | BackupTests.cs | `CurrentBackup_PassesTheCheck` |
| Sicherung ist zu alt | BackupTests.cs | `OldBackup_FailsTheCheck_EvenWhenItsFilesAreNew` |
| Noch keine Sicherung | BackupTests.cs | `NoBackup_FailsTheCheck` |
| Neueste Sicherung ist nicht vertrauenswürdig | BackupTests.cs | `UntrustedLatestBackup_FailsTheCheck` |
| Zielordner ist nicht erreichbar | BackupTests.cs | `MissingFolder_MakesTheCheckImpossible` |

`dotnet test --project Tests/Domain.Tests` → 99 PASS.
- [ ] **Step 2:** `deploy/.env.example`: Zahl der Geheimnisdateien und neue Dateien (`db_backup_password`, `backup_signing.key`, `backup_signing.pub`, `backup_encryption.pub`), `BACKUP_DIR`, `RESTORE_DIR` (nur zum Wiederherstellen, danach wieder entfernen), `BACKUP_RETENTION_DAYS`, `BACKUP_MEMORY`, `BACKUP_PIDS`. `.gitignore` und `.dockerignore`: `deploy/backups/`, `deploy/restore/`.
- [ ] **Step 3:** README, Abschnitt „Sicherung und Wiederherstellung“:
  - Schlüssel erzeugen (zwei Befehlsblöcke mit `gpg --quick-generate-key … rsa3072 encr never` bzw. `sign never`, Export; Verschlüsselungspaar **auf einem anderen Rechner** erzeugen, privaten Teil mit Passwort). Die Befehle einmal in einem Wegwerf-Container ausführen und so übernehmen, wie sie liefen.
  - Zielordner: muss existieren, für Benutzer 1654 beschreibbar sein und auf ein anderes Gerät führen oder kopiert werden. **Bei einem Netzlaufwerk vorher prüfen, dass es eingebunden ist**; sonst landet die Sicherung unbemerkt auf dem Server.
  - cron: `deploy/ops.sh backup` täglich, `deploy/ops.sh check` danach und regelmäßig; jeder Exitcode ungleich 0 alarmiert.
  - Getrennt sichern: Geheimnisdateien, Zertifikate samt früheren, `.env`, privater Entschlüsselungsschlüssel mit Passwort, öffentlicher Signierschlüssel.
  - Wiederherstellen: neuer Server, Geheimnisse und `.env` zurückspielen, `RESTORE_DIR` füllen, `deploy/ops.sh restore <Name>` (Zeitpunkt prüfen), `--confirm`, Startbefehl, `RESTORE_DIR` entfernen. Nach einem Abbruch das **neue** Ziel neu anlegen, mit deutlicher Warnung, dass `down -v` die Daten des Projekts löscht.
  - **Prüfliste danach:** Zeitraum seit der Sicherung bestimmen; seitdem gesperrte Konten erneut sperren; entzogene Administratorrollen erneut entziehen; Betroffene zu Passwortänderungen, entfernten Passkeys, 2FA und **verbrauchten Wiederherstellungscodes** informieren; gelöschte Konten erneut löschen; seitdem angelegte Konten fehlen.
  - Probe-Wiederherstellung regelmäßig durch den Betrieb; alle Grenzen aus der Spec.
  - Für eine früher angelegte Datenbank das einmalige SQL (mit `db_backup_password`, ohne das Passwort auf der Befehlszeile zu zeigen); dieses SQL an einer Wegwerf-Datenbank ausführen, bevor es in der README steht.
- [ ] **Step 4:** `docs/adr/0011-sicherung-und-wiederherstellung.md` (GnuPG statt OpenSSL mit Messwerten, Nur-Lese-Konto, Markierung und Zurücksetzen, Grenzen). Checkliste: Etappe 4a „umgesetzt, noch nicht abgenommen“, 4b offen. README-Status ebenso. `sec-agent`- und `devops-agent`-Skill um die Erfahrungen ergänzen. Spec: Status `in-progress`, Design um Abweichungen, DoD abhaken (ohne Abnahme).
- [ ] **Step 5:** `scripts/verify.sh` (im Hintergrund, vollständig grün). Danach: keine `app-prod*`-Reste, keine Schlüssel oder Sicherungen in `git status`, `app-postgres-data` vorhanden. `aspire start`, Anmeldeseite erreichbar, Kontoabfrage nur lesend (unverändert), `aspire stop`.
- [ ] **Step 6:** Commits (die Archivierung von Etappe 3 zuvor getrennt, falls der User sie noch nicht committet hat – nur auf seine Bitte):
```bash
git add -A && git commit -m "feat: add encrypted backup and verified restore" -m "Co-Authored-By: Claude Sonnet 5.5 <noreply@anthropic.com>"
```
und nach dem Festhalten der Ergebnisse `docs: record stage 19 results`.
- [ ] **Step 7:** Dem User berichten und auf die Abnahme warten. Nicht archivieren.

---

## Ergebnisse und Abweichungen (Ausführung am 2026-11-28)

### Abweichungen
- **Task 1:** `BACKUP_DIR` kam schon hier in die Testumgebung (ohne ihn scheitert der Dienst, wie gewollt). `ForeignDatabaseCertificate_KeepsTheApiStopped` scheiterte an den Netzresten der Planungsversuche; mit vorübergehend freiem Subnetz waren alle 12 `DatabaseTests` grün. Die Reste hat der User entfernt.
- **Task 2:** `FailedBackup_LeavesEarlierOnes` brauchte eine Sekunde Abstand: Zwei Läufe in derselben Sekunde lehnt das Skript richtig ab.
- **Task 6:** `BrowserSession` ist `public` (der gemeinsame Testaufbau ist öffentlich); eine `using`-Direktive fehlte in `DependencyInjection.cs`.
- **Vorfall bei den Gegenproben:** Der erste Lauf wurde mit dem Ende der Sitzung abgebrochen. Das Skript arbeitete direkt im Arbeitsverzeichnis; sein `finally` lief nicht, und in `deploy/backup/lib.sh` blieb das `return 0` aus Gegenprobe l stehen. Gefunden durch Einzelprüfung aller 17 Schutzmechanismen; committet war nichts. Ergebnisse und Skript waren mit dem Scratchpad verloren. Wiederholt in einer **Kopie** des Repositorys.
- **Zwei Tests verschärft** (Gegenproben rot, aber nur wegen der Meldung):
  - h: Ohne Startsperre startete die API trotzdem nicht, weil ihr vor dem Schemaschritt die Rechte fehlen. Die Sperre zählt, wenn der Schemaschritt während der Wartezeit abbricht. Der Test vergibt dafür jetzt die Rechte; ohne Sperre startet die API.
  - e: Beim bisherigen Ziel hätte auch die Prüfung auf Schlüssel abgelehnt. Neuer Test `TargetWithDatabaseContentOnly_IsRejected` (Ziel nur mit einer Tabelle); ohne Prüfung läuft die Wiederherstellung.

### Gegenproben
Alle 17 rot (a–q), e und h nach der Verschärfung erneut.
| # | Beobachtung ohne den Schutz |
|---|---|
| a | fremd signierte Sicherung wird angenommen |
| b | veränderte und abgeschnittene Sicherung wird nicht als verändert abgelehnt; Prüfbefehl meldet 0 |
| c | umbenannte Sicherung lehnt weiterhin der Manifestvergleich ab (zweite Schicht), nur mit anderem Grund |
| d | falscher Schlüssel wird erst nach der Prüfmeldung bemerkt statt vor jeder Änderung (Test scheitert an der Meldung) |
| e | Wiederherstellung in eine nicht leere Datenbank läuft |
| f | Wiederherstellung neben vorhandenen Schlüsseln läuft |
| g | Anwendung startet nach abgebrochener Wiederherstellung |
| h | API startet auf nicht zurückgesetztem Stand |
| i | alte Sitzung gilt (200), alter Link wirkt |
| j | gesicherte offene Nachricht wird versendet |
| k | Sicherungskonto kann schreiben und das Schema ändern |
| l | Aufräumen greift Ordner mit fremden Dateien an |
| m | nach gescheiterter Sicherung ist die alte gelöscht |
| n | alte Sicherung mit neuen Dateien gilt als aktuell |
| o | Sicherung aus der Zukunft gilt als in Ordnung |
| p | fehlender Ordner ergibt 1 statt 2 |
| q | **kurz vor der Wiederherstellung begonnene Sitzung wird akzeptiert (200)**; die Lücke aus der Planung ist damit belegt |

