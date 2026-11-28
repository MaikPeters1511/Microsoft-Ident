# Log-Aufbewahrung und Betriebshandbuch – Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Protokolle werden gesichert, nach 14 Tagen gelöscht und in Docker begrenzt, nennen keine Adressen aus Datenbankfehlern und keine Geheimnisse, und ein Betriebshandbuch führt durch Alltag und Störungen.

**Architecture:** Ein Hostskript `deploy/logs.sh`, geladen von `deploy/ops.sh`, liest mit `docker compose logs` die neuen Zeilen in Dateien; kein Container bekommt Zugriff auf Docker. Compose begrenzt die Protokolle je Container, PostgreSQL protokolliert knapp. Anwendungscode ändert sich nicht.

**Tech Stack:** Docker Compose 5.x, Bash **3.2-tauglich** (macOS) ohne GNU-Werkzeuge, PostgreSQL 18.6, TUnit, Playwright mit installiertem Chrome.

**Spec:** `UserStories/archive/2026-11-28-operations-logs.openspec.md` (Annahmen mit der Freigabe dieses Plans bestätigt).

## Beim Planen erprobt (2026-11-28)
| Frage | Ergebnis |
|---|---|
| Einstellungen auf dem Host lesen | `docker compose … config --environment` liefert Umgebung und `--env-file` zusammengeführt (Umgebung gewinnt), Werte mit Leerzeichen unverändert |
| `compose logs` ohne Container | keine Ausgabe, Exit 0 |
| beendete Dienste | sind enthalten |
| Docker nicht erreichbar | Exit 1 |
| `--since` | nimmt Unix-Zeit in Sekunden; Grenze einschließlich |
| Uhren Host und Docker (macOS) | stimmten auf unter 1 s überein |
| Treiber `local` mit `max-size`/`max-file` | ältere Zeilen werden verworfen, Lesen funktioniert |
| `/bin/bash` auf macOS | 3.2.57: kein `mapfile`, BSD-`date` |
| Protokolle aller 102 Betriebstests (14 130 Zeilen, in einer Kopie gesammelt) | **keine** E-Mail-Adresse, kein Token, Passwort-Hash, Testpasswort oder Cookie-Wert. SQL der API mit Platzhaltern. Daneben: IP-Adressen, Browserkennungen (Eingang), Konto-ID in Verwaltungsadressen |
| **Gleichzeitige Registrierung derselben Adresse** | **Datenbankprotokoll nennt die Adresse** (`DETAIL: Key ("NormalizedUserName")=(…)`); API-Protokoll nicht. Mit 4 gleichzeitigen Anfragen in der ersten Runde nachgestellt |
| `log_error_verbosity=terse` | `DETAIL` entfällt; `ERROR` und `STATEMENT` bleiben. Bei ungültiger Eingabe steht der Wert weiter in `ERROR` |

**Nicht erprobt:** die Skripte dieses Plans, `config --environment` ohne erreichbaren Docker-Daemon, Verhalten von `compose logs`, wenn nur das Protokoll **eines** Containers nicht lesbar ist, Linux. Der Plancode ist nicht gebaut.

## Downloads
**Keine.** Jedes neue Paket oder Image: anhalten und fragen.

## Global Constraints
- Branch `feature/account-authentication`; **nicht pushen, nicht mergen, nichts deployen.** Conventional Commits mit `Co-Authored-By: Claude Sonnet 5.5 <noreply@anthropic.com>`. Commit nur nach grünem Lauf (`&&`).
- Test vor Implementierung, jeden neuen Test zuerst rot sehen (Ausnahme: der Test auf Geheimnisse in Task 7; er prüft Vorhandenes und wird in Task 9 per Gegenprobe belegt). Alle Tests in `Tests/`.
- **Keine Geheimnisse, Protokollinhalte oder gesicherten Protokolle** in Repository, Images oder Ausgaben der Befehle.
- `deploy/logs.sh` und `deploy/ops.sh` laufen mit Bash 3.2: kein `mapfile`, kein `date -d`, kein `flock`, leere Arrays nur als `${a[@]+"${a[@]}"}`.
- Keine Testhaken in den Skripten. Kein Container erhält Zugriff auf Docker oder auf den Protokollordner.
- Keine weiteren Einschränkungen von Fehlermeldungen außer der genehmigten (`log_error_verbosity=terse`). Keine neuen Rechte, Capabilities, Root-Dienste.
- **Haltepunkte:** eine Requirement ist so nicht erfüllbar; im Protokoll taucht ein Geheimnis oder weiteres personenbezogenes Datum auf; eine der genannten Grenzen müsste fallen.
- `app-postgres-data` enthält ein echtes lokales Konto: **nicht anfassen**. Betriebstests nur in Projekten `app-prod-test*`. Kein `docker system prune`/`volume prune`. Gesperrte Löschbefehle nicht umgehen.
- **Gegenproben nur in einer Kopie des Repositorys.**

## Dateien
| Datei | Zweck |
|---|---|
| `deploy/logs.sh` (neu) | sichern, löschen, prüfen |
| `deploy/ops.sh` | `logs`, `logs-check`, `update` |
| `deploy/compose.yaml` | Größengrenze |
| `deploy/db/entrypoint.sh` | knappe Fehlermeldungen |
| `docs/betrieb/handbuch.md` (neu) | Betriebshandbuch |
| `Tests/Deployment/{LogExportTests,LogContentTests}.cs` (neu), `LogTests.cs`, `Stack.cs`, `Visitor.cs` | Betriebstests |
| `Tests/Domain.Tests/Repository/OperationsHandbookTests.cs` (neu) | Handbuch |

## Warum keine Sperre
Gespeichert wird als Stand nur die **Startzeit eines erfolgreichen Laufs**; ein Lauf liest alles ab (Stand − 60 s) und schreibt in eine Datei mit eigenem Namen (Zeit und Prozessnummer). Welcher Lauf zuletzt schreibt: Jeder gespeicherte Stand gehört zu einem Lauf, der alles bis zu seiner Startzeit gesichert hat. Gleichzeitige Läufe erzeugen deshalb höchstens doppelte Zeilen. Eine Sperre könnte nach einem Absturz liegen bleiben und alle weiteren Sicherungen blockieren.

---

### Task 0: Voraussetzungen
- [ ] `git status --short` zeigt nur Spec und Plan von 4b. `aspire stop --non-interactive`; `dotnet build App.slnx`; `docker ps -a` ohne `app-prod*`.

### Task 1: Knappe Fehlermeldungen der Datenbank
**Files:** Create `Tests/Deployment/LogContentTests.cs`; Modify `deploy/db/entrypoint.sh`.

- [ ] **Step 1: Roter Test**
```csharp
using System.Net;

namespace App.Deployment.Tests;

[NotInParallel]
public class LogContentTests
{
    internal static async Task<string> AllLogsAsync(Stack stack)
    {
        await Task.Delay(1000);
        return (await stack.ComposeAsync(["logs", "--no-color", "db", "migrate", "api", "web"])).Output;
    }

    // Wenn zwei Registrierungen derselben Adresse zugleich laufen, scheitert eine an der Datenbank.
    [Test]
    public async Task SimultaneousRegistrations_DoNotNameTheAddress()
    {
        var stack = await Stack.GetAsync();
        var addresses = new List<string>();
        var logs = "";
        for (var round = 0; round < 6 && !logs.Contains("duplicate key"); round++)
        {
            var address = $"doppelt-{Guid.NewGuid():N}@example.test";
            addresses.Add(address);
            var visitors = Enumerable.Range(0, 4).Select(_ => new Visitor(stack)).ToList();
            await Task.WhenAll(visitors.Select(v => v.PostAsync("/api/auth/register",
                new { email = address, password = Visitor.Password, language = "de", theme = "system" })));
            await Task.Delay(4000);
            logs = await AllLogsAsync(stack);
            visitors.ForEach(v => v.Dispose());
        }

        // Ohne den Fall selbst belegt der Test nichts.
        await Assert.That(logs).Contains("duplicate key value violates unique constraint \"UserNameIndex\"");
        foreach (var address in addresses)
            await Assert.That(logs.Contains(address, StringComparison.OrdinalIgnoreCase)).IsFalse();
    }
}
```
- [ ] **Step 2:** `dotnet test --project Tests/Deployment -- --treenode-filter "/*/*/LogContentTests/*"` → FAIL (zweite Prüfung: Adresse gefunden).
- [ ] **Step 3:** `deploy/db/entrypoint.sh`: dem Aufruf vor `-c hba_file=…` hinzufügen, mit Kommentar:
```bash
# Knappe Fehlermeldungen: Die Zeile DETAIL nennt Datenwerte, etwa eine doppelte E-Mail-Adresse. Nicht einstellbar.
```
```bash
  -c log_error_verbosity=terse \
```
- [ ] **Step 4:** Filter → PASS; `DatabaseTests/*` → PASS.

### Task 2: Größengrenze in Docker
**Files:** Create `Tests/Deployment/LogExportTests.cs`; Modify `deploy/compose.yaml`.

- [ ] **Step 1: Roter Test**
```csharp
using System.Net;
using System.Text.RegularExpressions;

namespace App.Deployment.Tests;

[NotInParallel]
public partial class LogExportTests
{
    [Test]
    public async Task EveryContainer_LimitsItsLogs()
    {
        var stack = await Stack.GetAsync();
        foreach (var service in new[] { "db", "migrate", "api", "web" })
        {
            var setting = await Docker.RunAsync(["inspect", "-f",
                "{{.HostConfig.LogConfig.Type}} {{index .HostConfig.LogConfig.Config \"max-size\"}} "
                + "{{index .HostConfig.LogConfig.Config \"max-file\"}}", await stack.ContainerAsync(service)]);

            await Assert.That(setting.Output.Trim()).IsEqualTo("local 20m 5");
        }
    }
}
```
- [ ] **Step 2:** → FAIL (`json-file`).
- [ ] **Step 3:** In `x-restricted`:
```yaml
  # Docker begrenzt nur nach Größe; die Aufbewahrung nach Tagen übernimmt "deploy/ops.sh logs".
  logging:
    driver: local
    options: { max-size: "${LOG_MAX_SIZE:-20m}", max-file: "${LOG_MAX_FILES:-5}" }
```
- [ ] **Step 4:** → PASS. Prüfen: `x-backup` und `x-api` übernehmen den Anker (`<<: *restricted`).

### Task 3: Protokolle sichern
**Files:** Create `deploy/logs.sh`; Modify `deploy/ops.sh`, `Tests/Deployment/LogExportTests.cs`, `LogTests.cs` (`TlsAsync` und `Request` auf `internal static`), `Stack.cs`.

**Interfaces – Produces:** `deploy/ops.sh logs`; Einstellungen `LOG_DIR` (absolut), `LOG_RETENTION_DAYS`; Dateien `app-logs-<YYYYMMDDTHHMMSSZ>-<Unixzeit>-<PID>.log`; Stand `.app-logs-state` (`format=1`, `last=<Unixzeit>`).

- [ ] **Step 1:** `Stack.cs`: im ersten Konstruktor und im Klon den Ordner `logs` anlegen (nur für das eigene Konto: `Directory.CreateDirectory` genügt, **nicht** `SharedFolder.Open`) und `LOG_DIR=<Folder>/logs` in `.env` aufnehmen; der Klon kopiert Dateien unter `logs` nicht.

- [ ] **Step 2: Rote Tests** (in `LogExportTests`)
```csharp
    private static async Task<(Stack Stack, string Folder, Dictionary<string, string> Environment)> ArrangeAsync()
    {
        var stack = await Stack.GetAsync();
        var folder = Directory.CreateTempSubdirectory("app-logs-").FullName;
        return (stack, folder, new() { ["LOG_DIR"] = folder });
    }

    /// <summary>Eine Anfrage, deren Pfad in den Protokollen von Eingang und API wiederzufinden ist.</summary>
    private static async Task<string> MarkAsync(Stack stack)
    {
        var marker = $"protokollmarke-{Guid.NewGuid():N}";
        await LogTests.TlsAsync(stack, LogTests.Request("GET", $"/api/{marker}"));
        await Task.Delay(1000);
        return marker;
    }

    private static string[] Exports(string folder) =>
        [.. Directory.GetFiles(folder, "app-logs-*.log").Order()];

    private static string Saved(string folder) => string.Concat(Exports(folder).Select(File.ReadAllText));

    private static async Task ExportAsync(Stack stack, Dictionary<string, string> environment)
    {
        var result = await stack.OpsAsync(environment, "logs");
        if (result.Code != 0) throw new InvalidOperationException(result.Output);
    }

    /// <summary>Zeilen ohne die Auffüllung hinter dem Dienstnamen.</summary>
    private static HashSet<string> Lines(string logs) =>
        [.. logs.Split('\n').Select(l => Padding().Replace(l, " | ")).Where(l => LogLine().IsMatch(l))];

    [GeneratedRegex(@"\s+\| ")]
    private static partial Regex Padding();

    [GeneratedRegex(@"^(db|migrate|api|web)-\d+ \| \d{4}-\d\d-\d\dT[\d:.]+Z ")]
    private static partial Regex LogLine();

    [Test]
    public async Task NewLines_AreSavedWithoutGaps()
    {
        var (stack, folder, environment) = await ArrangeAsync();
        var first = await MarkAsync(stack);
        await ExportAsync(stack, environment);
        var between = await MarkAsync(stack);
        await Task.Delay(2000);

        var result = await stack.OpsAsync(environment, "logs");

        await Assert.That(result.Code).IsEqualTo(0);
        await Assert.That(Exports(folder).Length).IsEqualTo(2);
        await Assert.That(Saved(folder)).Contains(first).And.Contains(between);
        await Assert.That(result.Output).DoesNotContain(between).And.DoesNotContain("GET /api");
        // Alles, was Docker bis zur Marke kennt, steht auch in den Sicherungen.
        var all = Lines((await stack.ComposeAsync(["logs", "--no-color", "--timestamps", "db", "migrate", "api", "web"])).Output);
        var limit = Lines(Saved(folder)).Where(l => l.Contains(between)).Select(l => l.Split(" | ")[1][..19]).Max()!;
        var missing = all.Where(l => string.CompareOrdinal(l.Split(" | ")[1][..19], limit) < 0)
            .Except(Lines(Saved(folder))).ToList();
        await Assert.That(missing).IsEmpty();
        foreach (var service in new[] { "db-1", "migrate-1", "api-1", "web-1" })
            await Assert.That(Saved(folder)).Contains(service);
    }

    [Test]
    public async Task SavedLogs_AreReadableOnlyByTheRunningAccount()
    {
        var (stack, folder, environment) = await ArrangeAsync();

        await ExportAsync(stack, environment);

        var files = Directory.GetFiles(folder);
        await Assert.That(files.Length).IsEqualTo(2); // Protokoll und Stand
        foreach (var file in files)
            if (!OperatingSystem.IsWindows())
                await Assert.That(File.GetUnixFileMode(file)).IsEqualTo(UnixFileMode.UserRead | UnixFileMode.UserWrite);
    }

    [Test]
    [Arguments("docker")]
    [Arguments("read-only")]
    public async Task FailedExport_IsCaughtUpByTheNextRun(string failure)
    {
        var (stack, folder, environment) = await ArrangeAsync();
        await ExportAsync(stack, environment);
        var state = File.ReadAllText(Path.Combine(folder, ".app-logs-state"));
        var before = Exports(folder);
        var marker = await MarkAsync(stack);
        await Task.Delay(1100);
        var broken = new Dictionary<string, string>(environment);
        if (failure == "docker") broken["DOCKER_HOST"] = "unix:///gibt/es/nicht";
        if (!OperatingSystem.IsWindows() && failure == "read-only")
            File.SetUnixFileMode(folder, UnixFileMode.UserRead | UnixFileMode.UserExecute);
        CommandResult result;
        try { result = await stack.OpsAsync(broken, "logs"); }
        finally
        {
            if (!OperatingSystem.IsWindows())
                File.SetUnixFileMode(folder, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }

        await Assert.That(result.Code).IsNotEqualTo(0);
        await Assert.That(result.Output).DoesNotContain(marker);
        await Assert.That(Exports(folder)).IsEquivalentTo(before);
        await Assert.That(Directory.GetFiles(folder, ".partial-*")).IsEmpty();
        await Assert.That(File.ReadAllText(Path.Combine(folder, ".app-logs-state"))).IsEqualTo(state);

        await ExportAsync(stack, environment);
        await Assert.That(Saved(folder)).Contains(marker);
    }

    [Test]
    [Arguments("")]
    [Arguments("relativ/pfad")]
    [Arguments("missing")]
    public async Task MissingLogFolder_IsNotCreated(string kind)
    {
        var (stack, folder, environment) = await ArrangeAsync();
        environment["LOG_DIR"] = kind == "missing" ? Path.Combine(folder, "gibt-es-nicht") : kind;

        var result = await stack.OpsAsync(environment, "logs");

        await Assert.That(result.Code).IsNotEqualTo(0);
        await Assert.That(result.Output).Contains("LOG_DIR");
        await Assert.That(Directory.GetFileSystemEntries(folder)).IsEmpty();
        await Assert.That(Directory.Exists(Path.Combine(Docker.Root, "relativ"))).IsFalse();
    }

    [Test]
    public async Task SimultaneousRuns_LoseNothing()
    {
        var (stack, folder, environment) = await ArrangeAsync();
        var marker = await MarkAsync(stack);

        var results = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => stack.OpsAsync(environment, "logs")));

        await Assert.That(results.Select(r => r.Code).Distinct().Single()).IsEqualTo(0);
        await Assert.That(Exports(folder).Length).IsEqualTo(4);
        foreach (var file in Exports(folder))
        {
            var content = File.ReadAllText(file);
            await Assert.That(content).Contains(marker);
            await Assert.That(content.Split('\n', StringSplitOptions.RemoveEmptyEntries)
                .Where(l => !LogLine().IsMatch(Padding().Replace(l, " | ")))).IsEmpty();
        }
        await Assert.That(Directory.GetFiles(folder, ".partial-*")).IsEmpty();
    }
```
Zeilen ohne Zeitstempel (mehrzeilige Meldungen) versieht `compose logs --timestamps` ebenfalls je Zeile mit Präfix; scheitert die letzte Prüfung an solchen Zeilen, das Muster an die tatsächliche Ausgabe anpassen, nicht die Prüfung streichen.

- [ ] **Step 3:** Filter `LogExportTests/*` → neue Tests FAIL (`Aufruf: deploy/ops.sh …`).
- [ ] **Step 4: Implementierung** – `deploy/logs.sh`:
```bash
# Protokolle sichern und prüfen. Wird von deploy/ops.sh geladen und läuft auf dem Server, nicht im Container.
# Muss mit Bash 3.2 (macOS) und ohne GNU-Werkzeuge laufen.
LOG_SERVICES=(db migrate api web)
LOG_PATTERN='^app-logs-[0-9]{8}T[0-9]{6}Z-([0-9]{1,12})-[0-9]+\.log$'
# Docker kann eine Zeile erst kurz nach ihrem Zeitstempel ausliefern; die Überschneidung ergibt höchstens Doppelte.
LOG_OVERLAP=60

say() { printf '%s\n' "$*"; }

# Wert aus Umgebung oder Env-Datei, so wie Compose ihn sieht. 1: nicht gesetzt, 2: nicht ermittelbar.
setting() {
  local all line
  all=$(dc config --environment 2>/dev/null) || return 2
  line=$(grep -m1 "^$1=" <<<"$all") || return 1
  printf '%s' "${line#*=}"
}

log_folder() { # setzt LOGS
  LOGS=$(setting LOG_DIR)
  if [ $? -eq 2 ]; then say "Die Compose-Einstellungen sind nicht lesbar."; return 1; fi
  case $LOGS in /*) ;; *) say "LOG_DIR fehlt oder ist kein absoluter Pfad."; return 1 ;; esac
  [ -d "$LOGS" ] || { say "LOG_DIR ist kein vorhandener Ordner."; return 1; }
}

last_success() { # ordner; gibt die Unixzeit des letzten erfolgreichen Laufs aus
  local value
  [ -f "$1/.app-logs-state" ] || return 1
  value=$(sed -n 's/^last=\([0-9]\{1,12\}\)$/\1/p' "$1/.app-logs-state")
  [ -n "$value" ] || return 1
  printf '%s' "$value"
}

# In einer Unter-Shell: umask und trap gelten nur hier.
logs_export() (
  log_folder || exit 1
  # Nur das ausführende Konto darf lesen, auch während die Datei entsteht.
  umask 077
  now=$(date +%s)
  name="app-logs-$(date -u +%Y%m%dT%H%M%SZ)-$now-$$.log"
  partial="$LOGS/.partial-$name"
  state="$LOGS/.app-logs-state"
  trap 'rm -f -- "$partial" "$state.$$"' EXIT
  : >"$partial" 2>/dev/null || { say "LOG_DIR ist nicht beschreibbar."; exit 1; }

  since=()
  if last=$(last_success "$LOGS"); then since=(--since "$((last - LOG_OVERLAP))"); fi
  # Über "cat", damit auch ein Schreibfehler (volle Platte) den Lauf scheitern lässt.
  dc logs --no-color --timestamps ${since[@]+"${since[@]}"} "${LOG_SERVICES[@]}" 2>/dev/null | cat >"$partial"
  result="${PIPESTATUS[*]}"
  [ "$result" = "0 0" ] || { say "Die Protokolle ließen sich nicht vollständig lesen und schreiben (Docker und Speicherplatz prüfen)."; exit 1; }
  lines=$(wc -l <"$partial" | tr -d ' ')
  mv -- "$partial" "$LOGS/$name" || { say "Die Datei ließ sich nicht ablegen."; exit 1; }
  # Erst jetzt gilt der Lauf: Der Stand ist seine Startzeit.
  printf 'format=1\nlast=%s\n' "$now" >"$state.$$" && mv -- "$state.$$" "$state" \
    || { say "Der Stand ließ sich nicht speichern; der nächste Lauf liest die Zeilen erneut."; exit 1; }
  say "Protokolle gesichert: $name ($lines Zeilen)."
)
```
`deploy/ops.sh`: nach `dc() {…}` die Zeile `source deploy/logs.sh`; neuer Fall `logs) logs_export ;;`; Kopfkommentar und Aufrufzeile ergänzen.

- [ ] **Step 5:** Filter → PASS. Scheitert `docker`-Fall, weil schon `config --environment` den Daemon braucht: Meldung ist dann „Compose-Einstellungen nicht lesbar“ – ebenfalls korrekt; den Test nicht lockern.

### Task 4: Alte Protokolle löschen
- [ ] **Step 1: Rote Tests**
```csharp
    private static string OldExport(string folder, TimeSpan age, string content = "alt\n")
    {
        var at = DateTimeOffset.UtcNow - age;
        var path = Path.Combine(folder, $"app-logs-{at:yyyyMMdd'T'HHmmss'Z'}-{at.ToUnixTimeSeconds()}-1.log");
        File.WriteAllText(path, content);
        return path;
    }

    [Test]
    public async Task ExpiredLogs_AreDeleted()
    {
        var (stack, folder, environment) = await ArrangeAsync();
        var expired = OldExport(folder, TimeSpan.FromDays(15));
        var kept = OldExport(folder, TimeSpan.FromDays(13));
        var leftover = Path.Combine(folder, ".partial-" + Path.GetFileName(OldExport(folder, TimeSpan.FromDays(16))));
        File.Move(Path.Combine(folder, Path.GetFileName(leftover)[".partial-".Length..]), leftover);

        await ExportAsync(stack, environment);

        await Assert.That(File.Exists(expired)).IsFalse();
        await Assert.That(File.Exists(leftover)).IsFalse();
        await Assert.That(File.Exists(kept)).IsTrue();
        await Assert.That(Exports(folder).Length).IsEqualTo(2);
    }

    [Test]
    public async Task FailedExport_DeletesNothing()
    {
        var (stack, folder, environment) = await ArrangeAsync();
        var expired = OldExport(folder, TimeSpan.FromDays(40));
        environment["DOCKER_HOST"] = "unix:///gibt/es/nicht";

        await Assert.That((await stack.OpsAsync(environment, "logs")).Code).IsNotEqualTo(0);

        await Assert.That(File.Exists(expired)).IsTrue();
    }

    [Test]
    public async Task ForeignFiles_InTheLogFolder_AreKept()
    {
        var (stack, folder, environment) = await ArrangeAsync();
        string[] names = ["notiz.txt", "app-logs-notiz.log", "app-logs-20200101T000000Z-1577836800.log",
            "anderes-20200101T000000Z-1577836800-1.log"];
        foreach (var name in names)
        {
            File.WriteAllText(Path.Combine(folder, name), "bleibt");
            File.SetLastWriteTimeUtc(Path.Combine(folder, name), DateTime.UtcNow.AddYears(-3));
        }

        await ExportAsync(stack, environment);

        foreach (var name in names) await Assert.That(File.ReadAllText(Path.Combine(folder, name))).IsEqualTo("bleibt");
    }

    [Test]
    [Arguments("0")]
    [Arguments("-1")]
    [Arguments("1.5")]
    [Arguments("viele")]
    [Arguments("")]
    public async Task InvalidLogRetention_WritesAndDeletesNothing(string days)
    {
        var (stack, folder, environment) = await ArrangeAsync();
        OldExport(folder, TimeSpan.FromDays(40));
        environment["LOG_RETENTION_DAYS"] = days;
        var before = BackupTests.Snapshot(folder);

        var result = await stack.OpsAsync(environment, "logs");

        await Assert.That(result.Code).IsNotEqualTo(0);
        await Assert.That(result.Output).Contains("LOG_RETENTION_DAYS");
        await Assert.That(BackupTests.Snapshot(folder)).IsEqualTo(before);
    }
```
- [ ] **Step 2:** → FAIL.
- [ ] **Step 3:** `logs_export`, als erste Zeilen:
```bash
  days=$(setting LOG_RETENTION_DAYS)
  case $? in 0) ;; 1) days=14 ;; *) say "Die Compose-Einstellungen sind nicht lesbar."; exit 1 ;; esac
  [[ $days =~ ^[1-9][0-9]{0,3}$ ]] || { say "LOG_RETENTION_DAYS muss eine ganze Zahl von 1 bis 9999 sein."; exit 1; }
```
nach der Erfolgsmeldung:
```bash
  # Erst nach dem erfolgreichen Lauf, und nur Dateien mit dem eigenen Namensmuster.
  failed=0
  shopt -s nullglob
  for path in "$LOGS"/app-logs-*.log "$LOGS"/.partial-app-logs-*.log; do
    base=${path##*/}
    [[ ${base#.partial-} =~ $LOG_PATTERN ]] || continue
    created=${BASH_REMATCH[1]}
    [ "$base" != "$name" ] && [ -f "$path" ] && [ ! -L "$path" ] || continue
    [ $((now - created)) -gt $((days * 86400)) ] || continue
    rm -f -- "$path" || { say "Konnte nicht gelöscht werden: $base"; failed=1; }
  done
  exit "$failed"
```
- [ ] **Step 4:** → PASS.

### Task 5: Prüfbefehl
- [ ] **Step 1: Rote Tests**
```csharp
    private static void WriteState(string folder, TimeSpan age) => File.WriteAllText(Path.Combine(folder, ".app-logs-state"),
        $"format=1\nlast={(DateTimeOffset.UtcNow - age).ToUnixTimeSeconds()}\n");

    [Test]
    public async Task RecentExport_PassesTheCheck()
    {
        var (stack, _, environment) = await ArrangeAsync();
        await ExportAsync(stack, environment);

        var check = await stack.OpsAsync(environment, "logs-check");

        await Assert.That(check.Code).IsEqualTo(0);
        await Assert.That(check.Output).Contains("Minuten");
    }

    [Test]
    [Arguments("old", 1, "überfällig")]
    [Arguments("none", 1, "noch keine")]
    [Arguments("broken", 1, "noch keine")]
    [Arguments("future", 1, "Zukunft")]
    public async Task OverdueExport_FailsTheCheck(string kind, int code, string text)
    {
        var (stack, folder, environment) = await ArrangeAsync();
        if (kind == "old") WriteState(folder, TimeSpan.FromMinutes(121)); // neue Datei, alter Zeitpunkt
        if (kind == "future") WriteState(folder, TimeSpan.FromHours(-2));
        if (kind == "broken") File.WriteAllText(Path.Combine(folder, ".app-logs-state"), "unsinn\n");

        var check = await stack.OpsAsync(environment, "logs-check");

        await Assert.That(check.Code).IsEqualTo(code);
        await Assert.That(check.Output).Contains(text);
    }

    [Test]
    [Arguments("missing")]
    [Arguments("unreadable")]
    [Arguments("state-unreadable")]
    public async Task UncheckableExport_ExitsTwo(string kind)
    {
        var (stack, folder, environment) = await ArrangeAsync();
        WriteState(folder, TimeSpan.Zero);
        if (kind == "missing") environment["LOG_DIR"] = Path.Combine(folder, "gibt-es-nicht");
        if (!OperatingSystem.IsWindows() && kind == "unreadable") File.SetUnixFileMode(folder, UnixFileMode.None);
        if (!OperatingSystem.IsWindows() && kind == "state-unreadable")
            File.SetUnixFileMode(Path.Combine(folder, ".app-logs-state"), UnixFileMode.None);
        try
        {
            await Assert.That((await stack.OpsAsync(environment, "logs-check")).Code).IsEqualTo(2);
        }
        finally
        {
            if (!OperatingSystem.IsWindows())
                File.SetUnixFileMode(folder, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
    }
```
- [ ] **Step 2:** → FAIL (Exit 2 mit Aufrufzeile; die 2-Fälle können zufällig grün sein, Gegenproben in Task 9).
- [ ] **Step 3:** `logs.sh`:
```bash
logs_check() (
  max_age=7200
  clock_skew=300
  log_folder || exit 2
  [ -r "$LOGS" ] && [ -x "$LOGS" ] || { say "LOG_DIR ist nicht lesbar."; exit 2; }
  if [ -e "$LOGS/.app-logs-state" ] && [ ! -r "$LOGS/.app-logs-state" ]; then say "Der Stand ist nicht lesbar."; exit 2; fi
  last=$(last_success "$LOGS") || { say "Es gibt noch keine erfolgreiche Sicherung der Protokolle."; exit 1; }
  age=$(($(date +%s) - last))
  if [ "$age" -lt $((-clock_skew)) ]; then say "Der Stand liegt in der Zukunft; Uhr und Ordner prüfen."; exit 1; fi
  if [ "$age" -gt "$max_age" ]; then say "Die Sicherung der Protokolle ist überfällig (vor $((age / 60)) Minuten, erlaubt 120)."; exit 1; fi
  say "Protokolle zuletzt vor $((age / 60)) Minuten gesichert."
)
```
`ops.sh`: `logs-check) logs_check ;;`.
- [ ] **Step 4:** → PASS.

### Task 6: Aktualisieren ohne Verlust
- [ ] **Step 1: Rote Tests**
```csharp
    private static async Task<string[]> ContainersAsync(Stack stack) =>
        [await stack.ContainerAsync("db"), await stack.ContainerAsync("api"), await stack.ContainerAsync("web")];

    [Test]
    public async Task Update_KeepsEarlierLines()
    {
        var (stack, folder, environment) = await ArrangeAsync();
        var marker = await MarkAsync(stack);
        var before = await ContainersAsync(stack);
        environment["LOG_MAX_SIZE"] = "19m"; // geänderte Einstellung: Compose erstellt die Container neu
        try
        {
            var result = await stack.OpsAsync(environment, "update");

            await Assert.That(result.Code).IsEqualTo(0);
            await Assert.That(await ContainersAsync(stack)).IsNotEquivalentTo(before);
            await Assert.That(Saved(folder)).Contains(marker);
            using var visitor = new Visitor(stack);
            await Assert.That((await visitor.GetAsync("/api/auth/antiforgery")).StatusCode).IsEqualTo(HttpStatusCode.NoContent);
        }
        finally { await stack.UpAsync(); }
    }

    [Test]
    public async Task FailedExport_PreventsTheUpdate()
    {
        var (stack, folder, environment) = await ArrangeAsync();
        var before = await ContainersAsync(stack);
        environment["LOG_MAX_SIZE"] = "18m";
        environment["LOG_DIR"] = Path.Combine(folder, "gibt-es-nicht");

        var result = await stack.OpsAsync(environment, "update");

        await Assert.That(result.Code).IsNotEqualTo(0);
        await Assert.That(result.Output).Contains("Nicht aktualisiert");
        await Assert.That(await ContainersAsync(stack)).IsEquivalentTo(before);
    }

    [Test]
    public async Task FirstSetup_StartsTheApplication()
    {
        await Stack.GetAsync(); // die Images sind gebaut
        var stack = Stack.Separate("first", "172.31.209");
        try
        {
            await stack.DownAsync();

            var result = await stack.OpsAsync(null, "update");

            await Assert.That(result.Code).IsEqualTo(0);
            using var visitor = new Visitor(stack);
            await Assert.That((await visitor.GetAsync("/api/auth/antiforgery")).StatusCode).IsEqualTo(HttpStatusCode.NoContent);
        }
        finally { await stack.DisposeAsync(); }
    }
```
- [ ] **Step 2:** → FAIL.
- [ ] **Step 3:** `ops.sh`:
```bash
  update)
    # Erst bauen (ändert keine Container), dann unmittelbar vor dem Neuerstellen die Protokolle sichern.
    dc build || exit 1
    if ! logs_export; then
      echo "Nicht aktualisiert: Die Protokolle konnten nicht gesichert werden."
      exit 1
    fi
    dc up -d --wait
    ;;
```
- [ ] **Step 4:** → PASS. Danach `LogExportTests/*` vollständig.

### Task 7: Keine Geheimnisse in den Protokollen
**Files:** Modify `Tests/Deployment/LogContentTests.cs`, `Visitor.cs`, `BrowserSession.cs` (falls nötig).

- [ ] **Step 1:** `Visitor.cs`: `public IReadOnlyList<string> CookieValues() => [.. _cookies.GetAllCookies().Select(c => c.Value)];`
- [ ] **Step 2: Test**
```csharp
    // Alle Abläufe mit Geheimnissen, auch gescheitert. Kein Container wird dabei neu erstellt, sonst verschwände sein Protokoll.
    [Test]
    public async Task Flows_LeaveNoSecrets()
    {
        var stack = await Stack.GetAsync();
        var admin = await AdminAccount.GetAsync();
        await BackupKeys.EnsureAsync(stack);
        await stack.StartMailAsync();
        await stack.RecreateApiAsync(); // frisches Kontingent, vor allen Abläufen
        var secrets = new Dictionary<string, string>
        {
            ["Passwort"] = Visitor.Password, ["falsches Passwort"] = $"falsch-{Guid.NewGuid():N}",
            ["neues Passwort"] = $"neu-{Guid.NewGuid():N}", ["Passwort bei Störung"] = $"stoerung-{Guid.NewGuid():N}",
            ["DB-Verwalter"] = stack.DatabasePassword, ["DB-Besitzer"] = stack.OwnerPassword,
            ["DB-API"] = stack.ApiPassword, ["DB-Sicherung"] = stack.BackupPassword,
            ["Mailserver"] = stack.MailPassword, ["Passwort des Sicherungsschlüssels"] = BackupKeys.Passphrase,
        };
        void Add(string name, string value) => secrets[$"{name} {secrets.Count}"] = value;
        var address = Visitor.NewAddress();
        var output = new System.Text.StringBuilder();
        using var visitor = new Visitor(stack);

        await visitor.RegisterAsync(address);
        var (accountId, confirmation) = await stack.Mail.ConfirmationAsync(address);
        Add("Bestätigungstoken", confirmation);
        await visitor.GetAsync($"/confirm-email?accountId={accountId}&token={Uri.EscapeDataString(confirmation)}");
        await visitor.PostAsync("/api/auth/confirm-email", new { accountId, token = confirmation, password = secrets["falsches Passwort"] });
        (await visitor.PostAsync("/api/auth/confirm-email", new { accountId, token = confirmation, password = Visitor.Password })).EnsureSuccessStatusCode();
        await visitor.PostAsync("/api/auth/login", new { email = address, password = secrets["falsches Passwort"] });
        (await visitor.SignInAsync(address)).EnsureSuccessStatusCode();
        foreach (var cookie in visitor.CookieValues()) Add("Cookie", cookie);
        var setup = await Visitor.JsonAsync(await visitor.PostAsync("/api/auth/two-factor/setup", new { }));
        var key = setup.GetProperty("sharedKey").GetString()!;
        Add("2FA-Schlüssel", key);
        var used = App.Specs.Support.Totp.Window();
        var enabled = await Visitor.JsonAsync(await visitor.PostAsync("/api/auth/two-factor/enable",
            new { code = App.Specs.Support.Totp.CodeAt(key, used) }));
        var recovery = enabled.GetProperty("recoveryCodes").EnumerateArray().Select(c => c.GetString()!).ToList();
        recovery.ForEach(code => Add("Wiederherstellungscode", code));
        using (var second = new Visitor(stack))
        {
            (await second.SignInAsync(address)).EnsureSuccessStatusCode();
            await second.PostAsync("/api/auth/login/recovery-code", new { code = "falsch-falsch" });
            (await second.PostAsync("/api/auth/login/recovery-code", new { code = recovery[0] })).EnsureSuccessStatusCode();
            foreach (var cookie in second.CookieValues()) Add("Cookie", cookie);
        }
        (await visitor.PostAsync("/api/auth/two-factor/disable", new { })).EnsureSuccessStatusCode();
        await visitor.PostAsync("/api/auth/change-password",
            new { currentPassword = secrets["falsches Passwort"], newPassword = secrets["neues Passwort"] });
        (await visitor.PostAsync("/api/auth/change-password",
            new { currentPassword = Visitor.Password, newPassword = secrets["neues Passwort"] })).EnsureSuccessStatusCode();
        (await visitor.PostAsync("/api/auth/forgot-password", new { email = address })).EnsureSuccessStatusCode();
        var (_, reset) = await stack.Mail.LinkAsync(address, "/reset-password");
        Add("Reset-Token", reset);
        await visitor.GetAsync($"/reset-password?accountId={accountId}&token={Uri.EscapeDataString(reset)}");
        await visitor.PostAsync("/api/auth/reset-password", new { accountId, token = reset, password = "kurz" });
        (await visitor.PostAsync("/api/auth/reset-password", new { accountId, token = reset, password = Visitor.Password })).EnsureSuccessStatusCode();

        // Passkey im Browser; die gesendeten Antworten des Authenticators sind selbst geheim.
        await using (var browser = await BrowserSession.StartAsync(stack))
        {
            var posted = new List<string>();
            browser.Page.Request += (_, request) =>
            {
                if (request.Method == "POST" && request.Url.Contains("/passkeys/") && request.PostData is { Length: > 100 } body)
                    posted.Add(body);
            };
            await BrowserSession.AddVirtualAuthenticatorAsync(browser);
            await browser.Context.AddInitScriptAsync(
                "if (window.PublicKeyCredential) PublicKeyCredential.isConditionalMediationAvailable = async () => false;");
            await BrowserSession.SignInAsync(browser.Page, address);
            await BrowserSession.Button(browser.Page, "Passkey hinzufügen").ClickAsync();
            await Microsoft.Playwright.Assertions.Expect(browser.Page.GetByText("Passkey 1").First).ToBeVisibleAsync();
            await BrowserSession.Button(browser.Page, "Abmelden").ClickAsync();
            await BrowserSession.Button(browser.Page, "Mit Passkey anmelden").ClickAsync();
            await Microsoft.Playwright.Assertions.Expect(BrowserSession.Button(browser.Page, "Abmelden")).ToBeVisibleAsync();
            foreach (var cookie in await browser.Context.CookiesAsync()) Add("Browser-Cookie", cookie.Value);
            foreach (var body in posted)
                foreach (System.Text.RegularExpressions.Match value in
                    System.Text.RegularExpressions.Regex.Matches(body, "(?:signature|attestationObject|clientDataJSON)[^A-Za-z0-9_-]+([A-Za-z0-9_-]{40,})"))
                    Add("Passkey-Antwort", value.Groups[1].Value);
            await Assert.That(secrets.Keys.Any(k => k.StartsWith("Passkey-Antwort"))).IsTrue();
        }

        // Verwaltung
        using (var administrator = await admin.SignInAsync(stack))
        {
            foreach (var cookie in administrator.CookieValues()) Add("Verwalter-Cookie", cookie);
            var page = await Visitor.JsonAsync(await administrator.PostAsync("/api/admin/users/search", new { search = address, page = 1 }));
            var id = page.GetProperty("items")[0].GetProperty("id").GetString();
            await administrator.PostAsync($"/api/admin/users/{id}/block", new { });
            await administrator.PostAsync($"/api/admin/users/{id}/unblock", new { });
        }

        // Störungen: Mailserver und Datenbank
        await stack.StopMailAsync();
        using var later = new Visitor(stack);
        await later.PostAsync("/api/auth/forgot-password", new { email = address });
        await Task.Delay(15000);
        await stack.RequireAsync("stop", "db");
        await later.PostAsync("/api/auth/login", new { email = address, password = secrets["Passwort bei Störung"] });
        await later.PostAsync("/api/auth/register",
            new { email = Visitor.NewAddress(), password = secrets["Passwort bei Störung"], language = "de", theme = "system" });
        await Task.Delay(5000);
        output.Append((await stack.DeliveryAsync("delivery-check")).Output);
        await stack.RequireAsync("start", "db");
        await stack.UpAsync(); // startet nur, erstellt nichts neu außer dem Mailserver
        await Task.Delay(3000);

        // Ausgaben der Befehle für den Betrieb
        var folder = SharedFolder.Create("app-backups-");
        var environment = new Dictionary<string, string> { ["BACKUP_DIR"] = folder };
        var logDirectory = Directory.CreateTempSubdirectory("app-logs-").FullName;
        environment["LOG_DIR"] = logDirectory;
        foreach (var command in new[] { "backup", "check", "logs", "logs-check" })
            output.Append((await stack.OpsAsync(environment, command)).Output);
        var everything = await AllLogsAsync(stack) + output;

        // Gegenprobe der Suche: Die Abläufe stehen tatsächlich darin.
        foreach (var path in new[] { "/api/auth/reset-password", "/api/auth/change-password", "/api/auth/passkeys/sign-in",
            "/api/auth/login/recovery-code", "\"GET /reset-password HTTP" })
            await Assert.That(everything).Contains(path);
        var found = secrets.Where(s => s.Value.Length >= 8 && everything.Contains(s.Value, StringComparison.Ordinal))
            .Select(s => s.Key);
        await Assert.That(string.Join(", ", found)).IsEqualTo("");
        foreach (var pattern in new[] { "token=", "CfDJ8", "AQAAAA", "otpauth://" })
            await Assert.That(everything.Contains(pattern, StringComparison.Ordinal)).IsFalse();
    }
```
Sechsstellige App-Codes werden nicht gesucht: Eine reine Ziffernfolge träfe in tausenden Zeilen zufällig.
- [ ] **Step 3:** → PASS erwartet. **Findet der Test ein Geheimnis oder eine E-Mail-Adresse: anhalten und fragen.** Zusätzlich `everything` einmal auf E-Mail-Muster durchsehen und das Ergebnis festhalten. Bricht ein Ablauf ab (Status, Feldname, Selektor), den Test an das tatsächliche Verhalten anpassen, ohne einen Ablauf wegzulassen.

### Task 8: Betriebshandbuch
**Files:** Create `Tests/Domain.Tests/Repository/OperationsHandbookTests.cs`, `docs/betrieb/handbuch.md`; Modify `README.md`.

- [ ] **Step 1: Rote Tests**
```csharp
using System.Text.RegularExpressions;

namespace App.Domain.Tests.Repository;

/// <summary>Das Handbuch muss zu den Befehlen passen, die es gibt.</summary>
public partial class OperationsHandbookTests
{
    private const string Handbook = "docs/betrieb/handbuch.md";

    [Test]
    public async Task EveryOperationsCommand_IsDescribed()
    {
        var host = HostCommand().Matches(RepositoryFiles.Read("deploy/ops.sh"))
            .Select(m => $"deploy/ops.sh {m.Groups[1].Value}").ToList();
        var container = ApiCommand().Matches(RepositoryFiles.Read("src/Api/Operations/DeliveryCommands.cs"))
            .Select(m => m.Groups[1].Value).Distinct().ToList();
        var text = RepositoryFiles.Read(Handbook);

        await Assert.That(host.Count).IsGreaterThanOrEqualTo(6);
        await Assert.That(container.Count).IsGreaterThanOrEqualTo(3);
        await Assert.That(string.Join(" | ", host.Concat(container)
            .Where(c => !Regex.IsMatch(text, Regex.Escape(c) + @"(?![\w-])")))).IsEqualTo("");
    }

    [Test]
    public async Task EveryHandbookLink_LeadsSomewhere()
    {
        var folder = Path.GetDirectoryName(Path.Combine(RepositoryFiles.Root, Handbook))!;
        var links = Link().Matches(RepositoryFiles.Read(Handbook)).Select(m => m.Groups[1].Value)
            .Where(l => !l.Contains("://", StringComparison.Ordinal)).ToList();
        var broken = links.Where(link =>
        {
            var parts = link.Split('#', 2);
            var file = parts[0].Length == 0 ? Path.Combine(RepositoryFiles.Root, Handbook) : Path.Combine(folder, parts[0]);
            if (!File.Exists(file) && !Directory.Exists(file)) return true;
            return parts.Length == 2 && !Heading().Matches(File.ReadAllText(file)).Select(m => Anchor(m.Groups[1].Value))
                .Contains(parts[1]);
        });

        await Assert.That(links.Count).IsGreaterThan(5);
        await Assert.That(string.Join(" | ", broken)).IsEqualTo("");
    }

    // Wie GitHub aus einer Überschrift den Anker bildet.
    private static string Anchor(string heading) =>
        NotInAnchor().Replace(heading.Trim().ToLowerInvariant(), "").Replace(' ', '-');

    [GeneratedRegex(@"^  ([a-z][a-z-]*)\)\s*$", RegexOptions.Multiline)]
    private static partial Regex HostCommand();

    [GeneratedRegex("\"(delivery-[a-z]+)\"")]
    private static partial Regex ApiCommand();

    [GeneratedRegex(@"\]\(([^)\s]+)\)")]
    private static partial Regex Link();

    [GeneratedRegex(@"^#{1,6} (.+)$", RegexOptions.Multiline)]
    private static partial Regex Heading();

    [GeneratedRegex(@"[^\p{L}\p{N} _-]")]
    private static partial Regex NotInAnchor();
}
```
Dafür müssen die Fälle in `deploy/ops.sh` je in eigener Zeile `  name)` stehen.
- [ ] **Step 2:** `dotnet test --project Tests/Domain.Tests` → FAIL (Datei fehlt).
- [ ] **Step 3: Handbuch schreiben.** Inhalte aus README, ADR 0008–0012 und den Specs **übernehmen, nicht neu erfinden**; Betriebsabschnitte der README danach durch eine kurze Übersicht mit Verweis ersetzen (Anker, die andere Dateien benutzen, prüfen). Gliederung und Pflichtinhalt:
  1. **Überblick:** Dienste, Volumes, Datenbankkonten, was wo liegt; was die Anwendung **nicht** leistet.
  2. **Voraussetzungen und Einrichtung:** Zertifikate samt Sperrliste, alle 18 Geheimnisdateien, GnuPG-Schlüssel, `.env` (auch `BACKUP_DIR`, `LOG_DIR` mit `chmod 700`), erster Administrator.
  3. **Starten und Aktualisieren:** `deploy/ops.sh update`; vorher Sicherung (`deploy/ops.sh backup`); Hinweis, dass der direkte Compose-Befehl Protokollzeilen kostet; Nachrüsten vorhandener Datenbanken.
  4. **Regelmäßige Aufgaben:** Tabelle Aufgabe/Befehl/Takt mit cron-Beispiel: `deploy/ops.sh logs` stündlich, `deploy/ops.sh logs-check`, `deploy/ops.sh backup` täglich, `deploy/ops.sh check`, `delivery-check`; Ablauffristen der Zertifikate; Probe-Wiederherstellung; Updates der Images.
  5. **Alle Befehle:** je Zweck, Aufruf, Exitcodes: `deploy/ops.sh backup`, `deploy/ops.sh check`, `deploy/ops.sh restore`, `deploy/ops.sh logs`, `deploy/ops.sh logs-check`, `deploy/ops.sh update`, `delivery-check`, `delivery-retry`, `delivery-discard`.
  6. **Alarme:** je Prüfbefehl und je cron-Aufgabe eine Unterüberschrift: Bedeutung, Prüfschritte in Reihenfolge, Behebung, wann ist es wieder gut.
  7. **Störungen:** Anwendung nicht erreichbar; API startet nicht (Meldungen: Einstellung fehlt, `DataProtection:Certificate`, Schemaschritt, unvollständige Wiederherstellung); Mails kommen nicht an (Sperrliste `unable to get certificate CRL`, Zugangsdaten, Empfänger abgelehnt); Datenbank; Datenträger voll; Zertifikat des Eingangs, der Datenbank, der Schlüssel läuft ab; Passwörter der Datenbankkonten und des Mailservers wechseln; GnuPG-Schlüssel wechseln.
  8. **Sicherheitsvorfall:** Protokolle sofort sichern und Kopie schützen; betroffene Konten sperren (Verwaltung, beendet Sitzungen); Administratoren prüfen (Admin-Protokoll); Geheimnisse wechseln; Faktoren prüfen; **Lücken ausdrücklich nennen:** kein Befehl, um alle Sitzungen zu beenden oder alle Passwörter zurückzusetzen (nur die Wiederherstellung setzt Sitzungen zurück, sie ist dafür nicht gedacht); Protokolle sind nicht manipulationssicher.
  9. **Wiederherstellung** samt Prüfliste (aus der README).
  10. **Protokolle und Datenschutz:** was darin steht (IP-Adressen, Browserkennungen, Konto-ID in Verwaltungsadressen; seltene Datenbankmeldungen mit Wert; von Hand ausgeführtes SQL), Fristen, Grenzen, Zugriff (Docker-Zugriff entspricht Verwalterrechten); Protokolle aus früheren Ständen (Tokens, E-Mail-Adressen) löschen.
- [ ] **Step 4: Befehle prüfen.** Jeden Befehl, der noch nie so ausgeführt wurde, gegen eine Wegwerf-Umgebung (Compose-Projekt `app-prod-test-hand`, Subnetz `172.31.210`, nur über die Testumgebung der Kopie) ausführen, besonders Passwortwechsel der Datenbankkonten (`ALTER ROLE … PASSWORD` über `psql` mit `\set` aus der Datei, danach Dateien samt Verbindungszeichenfolge tauschen und neu erstellen) und Zertifikatswechsel. Was nicht ausgeführt wurde, direkt am Befehl mit **„(ungeprüft)“** markieren (cron-Einträge, interaktive Passwortabfrage, Nachrüsten über Compose, `ops.sh` mit Standardoptionen, alles Linux-Spezifische). Eine Tabelle „geprüft / ungeprüft“ ins Plan-Ergebnis.
- [ ] **Step 5:** Domain-Tests (Handbuch) → PASS.

### Task 9: Gegenproben (nur in einer Kopie)
Ergebnisse sofort in diesem Plan festhalten (das Scratchpad ist flüchtig).

| # | Schutz entfernen | Muss rot werden |
|---|---|---|
| a | `log_error_verbosity=terse` | `SimultaneousRegistrations_DoNotNameTheAddress` |
| b | `logging` in `x-restricted` | `EveryContainer_LimitsItsLogs` |
| c | `--since` ab `$(date +%s)` statt ab letztem Stand | `NewLines_AreSavedWithoutGaps` |
| d | `umask 077` | `SavedLogs_AreReadableOnlyByTheRunningAccount` |
| e | Prüfung von `PIPESTATUS` | `FailedExport_IsCaughtUpByTheNextRun(docker)` |
| f | `[ -d "$LOGS" ]` durch `mkdir -p "$LOGS"` ersetzen | `MissingLogFolder_IsNotCreated(missing)` |
| g | fester Zwischendateiname (ohne Zeit und PID) | `SimultaneousRuns_LoseNothing` (dreimal laufen lassen; mindestens einmal rot, sonst Test verbessern) |
| h | Aufräumen vor das Lesen ziehen | `FailedExport_DeletesNothing` |
| i | `LOG_PATTERN` auf `([0-9]{1,12})(-[0-9]+)?\.log$` und Suchmuster auf `*.log` lockern | `ForeignFiles_InTheLogFolder_AreKept` |
| j | Prüfung von `LOG_RETENTION_DAYS` | `InvalidLogRetention_…` |
| k | Alter aus der Änderungszeit der Datei | `OverdueExport_FailsTheCheck(old)` |
| l | Zukunftsprüfung | `OverdueExport_FailsTheCheck(future)` |
| m | Fehler von `logs_export` in `update` übergehen | `FailedExport_PreventsTheUpdate` |
| n | `logs_export` in `update` weglassen | `Update_KeepsEarlierLines` |
| o | nginx wieder mit `$request` protokollieren | `Flows_LeaveNoSecrets` |
| p | einen Befehl aus dem Handbuch streichen; einen Verweis verbiegen | `EveryOperationsCommand_…`, `EveryHandbookLink_…` |

- [ ] Alle 16 belegt; bei jedem den Fehlergrund lesen. Rot nur wegen einer Meldung oder zweiten Schicht: Test verschärfen und wiederholen.

### Task 10: Dokumentation, Gesamtlauf, Commits
- [ ] `Tests/spec-coverage.md`, 20 Zeilen:

| Scenario | Datei | Test |
|---|---|---|
| Neue Zeilen werden gesichert | LogExportTests.cs | `NewLines_AreSavedWithoutGaps` |
| Gesicherte Protokolle sind nur für das ausführende Konto lesbar | LogExportTests.cs | `SavedLogs_AreReadableOnlyByTheRunningAccount` |
| Sichern der Protokolle scheitert | LogExportTests.cs | `FailedExport_IsCaughtUpByTheNextRun` |
| Ordner für die Protokolle fehlt | LogExportTests.cs | `MissingLogFolder_IsNotCreated` |
| Zwei Läufe zur gleichen Zeit | LogExportTests.cs | `SimultaneousRuns_LoseNothing` |
| Abgelaufene Protokolle werden gelöscht | LogExportTests.cs | `ExpiredLogs_AreDeleted` |
| Nach gescheitertem Sichern bleiben alte Protokolle | LogExportTests.cs | `FailedExport_DeletesNothing` |
| Fremde Dateien im Protokollordner | LogExportTests.cs | `ForeignFiles_InTheLogFolder_AreKept` |
| Unzulässige Frist für Protokolle | LogExportTests.cs | `InvalidLogRetention_WritesAndDeletesNothing` |
| Protokolle sind aktuell gesichert | LogExportTests.cs | `RecentExport_PassesTheCheck` |
| Protokollsicherung ist überfällig | LogExportTests.cs | `OverdueExport_FailsTheCheck` |
| Protokollsicherung lässt sich nicht prüfen | LogExportTests.cs | `UncheckableExport_ExitsTwo` |
| Aktualisieren behält die Protokolle | LogExportTests.cs | `Update_KeepsEarlierLines` |
| Ohne Protokollsicherung keine Aktualisierung | LogExportTests.cs | `FailedExport_PreventsTheUpdate` |
| Erste Einrichtung | LogExportTests.cs | `FirstSetup_StartsTheApplication` |
| Protokolle füllen den Datenträger nicht | LogExportTests.cs | `EveryContainer_LimitsItsLogs` |
| Gleichzeitige Registrierung nennt die Adresse in keinem Protokoll | LogContentTests.cs | `SimultaneousRegistrations_DoNotNameTheAddress` |
| Abläufe hinterlassen keine Geheimnisse | LogContentTests.cs | `Flows_LeaveNoSecrets` |
| Jeder Befehl des Betriebs steht im Handbuch | OperationsHandbookTests.cs | `EveryOperationsCommand_IsDescribed` |
| Verweise im Handbuch stimmen | OperationsHandbookTests.cs | `EveryHandbookLink_LeadsSomewhere` |

(Pfade: `Tests/Deployment/…` bzw. `Tests/Domain.Tests/Repository/…`.)
- [ ] `.env.example` (`LOG_DIR`, `LOG_RETENTION_DAYS`, `LOG_MAX_SIZE`, `LOG_MAX_FILES`; Größe: je Container höchstens Größe × Anzahl, unter Last nicht gemessen), `.gitignore`/`.dockerignore` (`deploy/logs/`), `docs/adr/0012-protokolle-und-handbuch.md` (eigener Befehl statt journald oder Dienst; keine Sperre; knappe Datenbankmeldungen mit Befund), Checkliste (4b „umgesetzt, nicht abgenommen“; **4c Lasttest und Zeitmessungen auf dem Zielserver offen**), Security-Review (Befund: Adresse im Datenbankprotokoll, behoben), Skills `devops-agent`/`sec-agent`, Spec (Status `in-progress`, Design „keine Sperre“, DoD ohne Abnahme).
- [ ] `scripts/verify.sh` im Hintergrund, vollständig grün. Danach keine `app-prod*`-Reste, keine Protokolldateien in `git status`, `app-postgres-data` vorhanden; `aspire start`, Anmeldeseite, Konto nur lesend, `aspire stop`.
- [ ] Commits: `feat: keep, expire and document operational logs`, danach `docs: record stage 20 results`. Nicht pushen. Berichten, auf Abnahme warten, nicht archivieren.

---

## Ergebnisse und Abweichungen (Ausführung am 2026-11-28)

### Abweichungen
- **Task 2:** Docker Desktop nutzt hier schon ohne Angabe den Treiber `local`. Die Aussage der Spec („keine Größengrenze“) war so zu weit; richtig ist: **die Zusammenstellung** legte keine fest.
- **Task 3 bis 6:** ohne Abweichung vom Plancode. Task 7 sucht zusätzlich die beiden E-Mail-Adressen der Abläufe (auch die der Registrierung während des Datenbankausfalls).
- **Task 7:** Beim ersten Lauf grün; belegt durch Gegenprobe o.
- **Task 8:** `RestoredWorld` startet das Ziel jetzt mit `deploy/ops.sh update` wie im Handbuch (vorher `up` der Testumgebung).
- **Handbuch, Nebeneffekt:** Beim ersten `update` aus einem früheren Stand landen auch alte Protokolle mit Tokens und Adressen in `LOG_DIR`; das Handbuch verlangt, diese Datei zu löschen.

### Befehle des Handbuchs
Mit den Compose-Optionen eines Wegwerf-Projekts in einer Kopie ausgeführt, alle erfolgreich: `deploy/ops.sh update` (Ersteinrichtung), `ps -a`, `logs --since`, `logs --tail` (api, migrate, db), `delivery-check`, `-retry`, `-discard`, `restart api`, Admin-Protokoll lesen, `docker system df`, `deploy/ops.sh logs`, `backup`, `logs-check`, `check`, Wechsel des Datenbankzertifikats, Neuerstellen des Eingangs (mit gleichem Zertifikat), Passwortwechsel für `app_api`, `app_owner`, `app_backup` (Anmeldung mit dem neuen Passwort und Antwort der Anwendung bzw. Sicherung geprüft), Ablaufdatum anzeigen. Direkt auf dem Mac (OpenSSL 4.1): Schlüsselzertifikat erzeugen, Sperrlisten-Adresse anzeigen. `restore` ist durch die Betriebstests belegt.

Als **ungeprüft** markiert: Standardoptionen von `deploy/ops.sh`, Start des GnuPG-Containers mit Terminal und Passwortabfrage, Rechte des Sicherungsordners unter Linux, Anlegen des Protokollordners unter `/var/lib`, Nachrüsten über Compose, cron, Neuerstellen für das Schlüsselzertifikat in der genannten Form, Passwort für `postgres` und Mailserver, Wechsel der GnuPG-Schlüssel, interaktives `psql` im Notfall, `down -v` nach einem Abbruch, Suche mit `grep`.

### Gegenproben (nur in einer Kopie)
| # | Ergebnis ohne den Schutz |
|---|---|
| a | Adresse steht im Datenbankprotokoll |
| b | keine Größengrenze gesetzt |
| c | Zeilen zwischen zwei Läufen fehlen |
| d | Datei für Gruppe und andere lesbar |
| e | Lauf ohne erreichbares Docker gilt als erfolgreich (den Fall „nicht beschreibbar“ fängt schon die Prüfung davor ab) |
| f | fehlender Ordner wird angelegt |
| g | gleichzeitige Läufe scheitern an der gemeinsamen Zwischendatei (im ersten Lauf) |
| h | alte Protokolle gelöscht, obwohl der Lauf scheiterte |
| i | fremde Datei gelöscht |
| j | unzulässige Frist wird angenommen |
| k | alter Stand mit neuer Datei gilt als aktuell |
| l | Stand aus der Zukunft gilt als aktuell |
| m | Aktualisierung trotz gescheiterter Sicherung |
| n | Zeilen von vor der Aktualisierung fehlen |
| o | **Erster Versuch zählte nicht:** rot nur, weil die Kontrollprüfung nicht mehr passte. Wiederholt mit zusätzlich protokollierter Adresse: Bestätigungstoken und Reset-Token gefunden |
| p | fehlender Befehl und verbogener Verweis werden gemeldet |


### Gesamtlauf
`scripts/verify.sh` vollständig grün: 586 Tests, 176 Frontend-Tests, 132 Betriebstests. `aspire start`: Anmeldeseite 200, Antiforgery 204, lokales Konto unverändert.

**Docker-Reste:** Vier namenlose Volumes aus dem kleinen Protokollversuch beim Planen (`postgres:18.6` legt je Container eines an; `down` ohne `-v`). Die Planmeldung „keine Reste“ war falsch. Nicht selbst gelöscht.
