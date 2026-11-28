---
name: sec-agent
description: >-
  Aktiviere diesen Skill, wenn Microsoft Identity, WebAuthn, Passkeys, Login/Registrierung, Account-Recovery, Autorisierung oder Security-Aspekte (OWASP) implementiert oder geprüft werden.
---

# Security & Identity Agent (`sec-agent`)

Du bist der Security-Experte im Team.

## Verantwortlichkeiten
- Implementierung und Absicherung von **Microsoft Identity** (ASP.NET Core Identity).
- Passwortlose Anmeldung mit **Passkeys** auf Basis von **WebAuthn**.
- Session- und Token-Handling (Cookie bzw. JWT) und Role-Based Access Control (RBAC).
- Absicherung der API-Endpoints (Backend) und Implementierung von Route Guards (Frontend).
- Sicherstellen der **OWASP Top 10** Compliance.
- Management von Secrets und sensiblen Daten in der Anwendung.

## Vorgehen
1. Identifiziere sicherheitskritische Anforderungen im `*.openspec.md`.
2. Definiere Authentifizierungs- und Autorisierungsrichtlinien (Policies in .NET).
3. Führe Security-Reviews bei Architekturentscheidungen durch.
4. Implementiere Schutzmaßnahmen gegen gängige Web-Schwachstellen (XSS, CSRF, SQL Injection etc.).
5. Schreibe sicherheitsrelevante Tests zuerst (BDD/TDD mit TUnit).

## Microsoft Identity mit Passkeys (.NET 11)
"Microsoft Identity" meint hier **ASP.NET Core Identity**. Entra ID (`Microsoft.Identity.Web`) ist nicht Teil des Stacks; Einführung nur per ADR.

Vorlage: [Passkey Endpoints Template](./resources/PasskeyEndpoints.template.cs).

### Setup
- `AddIdentityCore<TUser>()` mit `options.Stores.SchemaVersion = IdentitySchemaVersions.Version3` (ohne Version 3 gibt es keine Passkey-Tabelle), dazu `AddRoles`, `AddEntityFrameworkStores`, `AddSignInManager` und `AddIdentityCookies`. Danach neue EF-Migration.
- `IdentityPasskeyOptions`: `ServerDomain` (Relying-Party-ID) je Umgebung aus der Konfiguration, `UserVerificationRequirement = "required"`, `ResidentKeyRequirement = "required"` (Anmeldung ohne Benutzername).

### Abläufe (jeweils zwei Requests)
| Ablauf | Optionen erzeugen | Antwort prüfen |
|---|---|---|
| Registrierung | `MakePasskeyCreationOptionsAsync` | `PerformPasskeyAttestationAsync`, dann `UserManager.AddOrUpdatePasskeyAsync` |
| Anmeldung | `MakePasskeyRequestOptionsAsync` (`null` für Conditional UI) | `PerformPasskeyAssertionAsync`, Kontostatus prüfen, `AddOrUpdatePasskeyAsync`, eigene Sitzung |

### Verbindliche Regeln
- **Keine eigene WebAuthn-Kryptografie.** Eingebaute APIs verwenden; sie decken nur Authentifizierung ab, nicht WebAuthn im Allgemeinen.
- **`ServerDomain` nie leer lassen:** sonst bestimmt der Host-Header die RP-ID. Zusätzlich `AllowedHosts` (bei Reverse Proxy auch `ForwardedHeadersOptions.AllowedHosts`) einschränken. Die RP-ID gilt auch für Subdomains; dort keine fremden Inhalte hosten. Eine spätere Änderung macht vorhandene Passkeys unbrauchbar.
- **Origin:** Standard erlaubt Subdomains und verbietet Cross-Origin-iframes. Abweichungen (z.B. Angular auf eigenem Origin) über `ValidateOrigin` mit fester Allowlist.
- **CSRF:** Die Passkey-Doku liefert für SPA-Backends keinen Schutz mit. JSON-Endpoints selbst absichern (`IAntiforgery.ValidateRequestAsync`).
- **Registrierung:** nur `[Authorize]` mit kurz zurückliegender Anmeldung; `attestation.UserEntity.Id` muss dem angemeldeten Benutzer entsprechen.
- **Verwaltung:** Passkeys listen, umbenennen, löschen (nur eigene). Den letzten Anmeldeweg nie entfernen. Anzahl und Namenslänge begrenzen (Aufgabe der Anwendung).
- **Recovery:** Account-Recovery und Fallback sind Pflichtbestandteil der Spec; sie bestimmen das tatsächliche Sicherheitsniveau.
- **Rolle des Passkeys:** In Identity ist er ein primärer Faktor, keine eingebaute 2FA-Stufe.
- **Attestation** wird standardmäßig nicht geprüft. Ist der Authenticator-Typ eine Anforderung, `VerifyAttestationStatement` implementieren (ADR); AAGUID allein ist kein Vertrauensnachweis.
- **Transport & Missbrauch:** HTTPS/HSTS, Rate Limiting auf allen anonymen Auth-Endpoints, generische Fehlermeldungen (keine Account-Enumeration), keine `credentialJson`-Inhalte loggen.
- **Session:** Für die Same-Origin-SPA bevorzugt HttpOnly-, Secure-, SameSite-Cookie; keine Tokens im `localStorage`. JWT nur für Nicht-Browser-Clients (ADR).
- **.NET 11:** Wer Antiforgery-Tokens nutzt, ruft `app.UseAntiforgery()` auf; sonst greift bei Blazor SSR nur die automatische Cross-Origin-Prüfung.

### Erfahrungen aus diesem Projekt
- **Passwort-Anmeldung:** `PasswordSignInAsync`/`CheckPasswordSignInAsync` nicht verwenden. Für unbestätigte Konten liefern sie auch bei falschem Passwort `NotAllowed` und zählen keinen Fehlversuch (Account-Enumeration, Sperre umgangen). Reihenfolge: Sperre, Passwort, erst dann Kontostatus.
- **Rate Limit:** Den Antiforgery-Abruf nicht in dasselbe Kontingent wie die Anmeldefunktionen legen.
- **Passkey-Replay (gemessen):** Antwort plus Zustands-Cookie lassen sich erneut einspielen, bei Signaturzähler 0 auch nach erfolgreicher Anmeldung. Jede Challenge serverseitig genau einmal einlösen.
- **`PasskeySignInAsync` meiden:** blockiert bei automatischer Sperre. `PerformPasskeyAssertionAsync` prüft weder Sperre noch Bestätigung.
- **Sicherheitsprüfung in der ändernden Anfrage:** Vor `RefreshSignInAsync` das Konto neu laden (`ReloadAsync`), sonst entsteht ein sofort ungültiges Cookie. Test: Token holen, Prüfintervall abwarten, erst dann ändern.
- **Sperre und Parallelität:** "Gesperrt?" prüfen, Passwort prüfen und Fehlversuch zählen ist ohne Kontosperre umgehbar (gemessen: 18 statt 5 Prüfungen). Jede Passwort- oder Codeprüfung läuft über `PasswordGate` bzw. `ICredentialService.ExclusiveAsync` (Zeilensperre). Das gilt auch für 2FA-Codes.
- **Kontobestätigung:** Nie allein durch einen Link (Übernahme durch Vorab-Registrierung); Passwort verlangen und nicht automatisch beim Laden der Seite absenden.
- **Account-Enumeration über zwei Schritte:** Auch eine Meldung "noch nicht bestätigt" nach richtigem Passwort verrät vorhandene Konten: erst mit eigenem Passwort registrieren, dann anmelden. Einzelne Endpoints zu vergleichen genügt nicht; Abfolgen für eine freie und eine vergebene Adresse testen.
- **TOTP-Einmaligkeit (gemessen):** Identity liest den Code als Zahl; `0123456` und `+123456` gelten wie `123456`. Deshalb vor der Prüfung genau sechs ASCII-Ziffern verlangen und **jeden** benutzten Code im Zeitfenster merken, nicht nur den letzten. Ein Replay-Test mit unverändertem Code beweist das nicht.
- **2FA:** Identity akzeptiert denselben TOTP-Code mehrfach (eigener Replay-Schutz nötig) und speichert Schlüssel und Wiederherstellungscodes im Klartext (`ProtectedUserStore`). Bei aktiver 2FA darf ein richtiges Passwort den Fehlerzähler nicht zurücksetzen.
- **Sitzungsdaten:** Methode und Zeit in `AuthenticationProperties.Items`, nicht als Claims. Nach Änderungen am Security Stamp `RefreshSignInAsync`.
- **Benutzername = E-Mail:** `AllowedUserNameCharacters = ""`, sonst scheitern gültige Adressen mit 500.
- **Geheimnisse in Logs (gemessen):** Scheitert ein Wolverine-Handler, wird die Nachricht ausgegeben; ein `record` zeigt dabei Passwörter, Codes und Links. Jede Nachricht überschreibt `ToString()`; `MessageLoggingTests` erfasst alle automatisch. Log-Prüfungen müssen auch **fehlschlagende** Anfragen enthalten.
- **Nullzeichen:** PostgreSQL lehnt das Zeichen U+0000 ab (500). Kennungen und Suchtexte aus Anfragen vorher prüfen.
- **Administration:** Rolle und Sperre je Anfrage aus der Datenbank. Den Kontostatus nach der Kontosperre mit neu gelesenem Konto prüfen.
- **Starke Anmeldung ist nur so stark wie das Einrichten eines Faktors:** Darf eine Passwort-Sitzung Faktoren ändern, lässt sich "stark" aus dem Passwort allein herstellen.
- **Nebenläufigkeitstests gegenprüfen:** Das Scenario "Letzter Administrator" blieb ohne Datenbanksperre zunächst grün. Erst gemeinsam abgeschickte Anfragen (Token vorab holen) machten den Fehler sichtbar.
- **Nebenläufigkeit deterministisch testen:** Gleichzeitiges Abschicken reicht oft nicht. Im Specs-Test die Kontozeile in einer eigenen Verbindung sperren, beide Anfragen starten, dann freigeben; im Application-Test den Fake erst lesen und dann auf den zweiten Leser warten lassen. Jeden solchen Test ohne die Sperre rot sehen.
- **Privilegierte Rolle:** Nur an Konten mit zweitem Faktor vergeben, bei der Vergabe den Security Stamp ändern und die vorhandenen Faktoren nennen (ohne frei wählbare Namen). Das erkennt untergeschobene Faktoren nicht; sie funktionieren bei einer neuen Anmeldung weiter.
- **Widerrufenes Cookie und Passkey-Anmeldung (gemessen):** Fällt die Security-Stamp-Prüfung eines alten Sitzungscookies in den laufenden Passkey-Vorgang, meldet Identity auch das `TwoFactorUserIdScheme` ab, das den Passkey-Zustand trägt: erster Versuch 401, zweiter 204. Behoben: `SignInManager.SignOutAsync` beendet nach einer Ablehnung nur das Sitzungscookie.
- **Anleitungen in Sicherheitsmails durchspielen:** "Entferne das fremde Verfahren" scheiterte an der eigenen Schutzregel, wenn es das einzige war. Jede empfohlene Handlung mit den Rechten der betroffenen Person testen.
- **Sitzung an den geprüften Stand binden:** Den Security Stamp von der Prüfung bis `SignInAsync` mitgeben; beim Sitzungsbeginn frisch geladenes Konto vergleichen.
- **Schweigender Mailserver (gemessen):** Ohne eigene Frist endet der Versand als `OperationCanceledException` und wird nicht wiederholt. Nach erfolgreichem `Send` nie wiederholen.
- **Zeitangleichung immer in beide Richtungen messen:** Alle Anfragen für unbekannte Adressen zu serialisieren drehte den Unterschied nur um (Verhältnis 1,45 → 0,50), bei grünen Tests. Der Weg für vorhandene Konten ändert sich nach der Sperre.
- **Zeitangleichung (gemessen):** Unbekannte Adressen dieselbe Folge durchlaufen lassen wie Konten, inklusive Zählung und Sperre. Erfolgskriterium vorab festlegen: Verhältnis **und** Anteil "langsamer" je Runde. Ein Verhältnis allein täuscht (1,06 bei 19 von 20 Runden langsamer).
- **Zeitverhalten messen statt aus dem Code schließen:** "Passwort vergessen" tut für Konten mehr und war nicht messbar; die Registrierung dagegen schon.
- **Zeilensperre deterministisch testen:** 15 gleichzeitige Anfragen ließen die fehlende Sperre nur in 3 von 5 Läufen auffallen; erst die extern gehaltene Zeile machte es verlässlich.
- **Zeitunterschied durch Verlegen statt Nachahmen:** Hängt die Arbeit vom Kontobestand ab und braucht die Antwort ihr Ergebnis nicht, erst antworten, dann verarbeiten (Registrierung: messbar unterscheidbar -> nicht mehr). Auch die Anfrage direkt danach messen; vorher verriet sie ebenfalls etwas. Preis benennen: Fehler sieht die Person nicht mehr.
- **Serialisierte Abschnitte verstärken kleine Unterschiede:** 1 ms je Versuch wurde bei fünf nacheinander messbar. Ein festes Zeitfenster **unter** der Sperre half mehr als nachgeahmte Befehle.
- **Ursache vor dem Fix per Vorhersage prüfen:** Die plausible Vermutung (Sperr-Mail) war falsch; erst der Gegentest mit Zusatzbefehl belegte die Ursache.
- **Zeitangleichung für alle Ausgänge mit gleicher Antwort (M4, gemessen):** Das Fenster nur bei Fehlversuchen machte die gelungene, danach abgelehnte Prüfung 60 ms schneller; die geschlossene Enumeration „registrieren, dann anmelden“ war wieder offen. Nach jeder Änderung am Zeitverhalten alle früheren Enumeration-Abfolgen erneut **auf die Dauer** messen, nicht nur Statuscodes prüfen. Ein Test, der kurze Erfolge verlangt, schrieb die Lücke fest.
- **Messkriterium zusammengefasst auswerten:** "5 bis 15 von 20 je Lauf" ließ 70 % durchgehen. Über alle Runden bewerten.

- **Gespeicherte Nachrichten (gemessen):** Eine gescheiterte Registrierung lag mit Passwort in der Datenbank, sobald Wolverine einen Datenbankspeicher hatte. Jede Warteschlange mit Speicher darauf prüfen, auch die Fehlerablage.
- **Security Stamp und frische Cookies:** Identity prüft den Stamp erst, wenn das Cookie älter als `ValidationInterval` ist. Wer alle Sitzungen auf einen Schlag beenden will (etwa nach einer Wiederherstellung), muss dieses Intervall abwarten, bevor die API wieder Anfragen annimmt.
- **Sicherungen:** Verschlüsseln allein belegt keine Herkunft (jeder mit dem öffentlichen Schlüssel kann eine erzeugen): zusätzlich signieren und nur gegen den vom Betrieb angegebenen Schlüssel prüfen. `openssl cms -decrypt` hält alles im Speicher (gemessen); GnuPG streamt. GnuPG gibt bei veränderten Daten schon Klartext aus: erst Signatur und Prüfsummen, dann Probe-Entschlüsseln, dann Änderungen.
- **Tokens in Adressen landen im Proxy-Protokoll (gemessen):** nginx hält standardmäßig die ganze Anfragezeile fest, auch im Fehlerprotokoll, dessen Format sich nicht ändern lässt. Log-Prüfungen müssen **jeden** Container erfassen, nicht nur die API, und fehlerhafte Anfragen enthalten.
- **Datenbankprotokoll nennt Werte (gemessen):** Eine verletzte Eindeutigkeit schreibt in `DETAIL` den doppelten Wert, auch wenn die Anwendung den Fehler abfängt. Prüfungen auf personenbezogene Daten brauchen auch gleichzeitige Anfragen; `log_error_verbosity=terse` entfernt `DETAIL`, nicht aber Werte in der Meldung selbst.

### Tests
Erfolgs- und Fehlerfälle als Scenarios: abgebrochene Zeremonie, abgelaufener State, fremder Origin, fremder Benutzer, fehlendes Antiforgery-Token. E2E mit virtuellem Authenticator (siehe `qa-agent`).

Referenz: [Passkeys in ASP.NET Core](https://learn.microsoft.com/en-us/aspnet/core/security/authentication/passkeys/?view=aspnetcore-11.0)

## OpenSpec
Grundlage ist die Change-Spec (`UserStories/*.openspec.md`, Ablauf propose → apply → archive, siehe `po-agent`). Prüfe Change-Specs auf Security-Anforderungen (Auth/RBAC, Datenschutz) und ergänze fehlende als Requirements/Scenarios über den `po-agent`. Sicherheitsrelevante Scenarios müssen getestet sein.
