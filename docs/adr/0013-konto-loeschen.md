# 0013 – Konto löschen und Datenexport

Status: angenommen (Entwurf 2026-12-17, Abnahme offen)

## Kontext
Inhaber konnten ihr Konto und ihre Daten nicht selbst entfernen oder abrufen ([Spec](../../UserStories/account-deletion-export.openspec.md)). Für einen Betrieb mit personenbezogenen Daten fehlten Auskunft und Löschung als Selbstbedienung.

## Entscheidungen des Product Owners
- Löschen **mit 14 Tagen Bedenkzeit**, in der das Konto nicht nutzbar ist und der Widerruf möglich bleibt.
- Der Export enthält alle fachlichen Daten und einen **Nachrichtenverlauf** (nur Art und Zeitpunkt).
- Administratoren dürfen löschen, **außer sie wären der letzte.**

## Entscheidung
- **Zustand am Konto statt eigener Tabelle:** drei Spalten an `AspNetUsers` (`DeletionRequestedAt`, `DeletionDueAt`, `DeletionId`), wie schon `BlockedAt`. Die Löschfrist ist **getrennt von Sperren**: Weder ein Ablauf der automatischen Sperre noch das Entsperren hebt sie auf. Sie wird in `SessionService.StartAsync` und `AccountSignInManager` geprüft, damit jeder Weg (Passwort, zweiter Faktor, Passkey) erfasst ist; die Ablehnung gleicht der bei einer anderen abgelehnten Anmeldung.
- **Widerrufslink ohne Ablage:** ein mit Data Protection erzeugtes, bis zur Fälligkeit gültiges Token mit „Konto|Löschkennung“. Es hängt **nicht** am Security Stamp (ein zurückgesetztes Passwort entwertete es sonst), steht nie in gespeicherten Nachrichten (der Link entsteht erst bei der Zustellung) und wird durch das Löschen der Kennung beim Widerruf einmalig. Widerruf verlangt Link **und** Passwort, Fehlversuche zählen zur Kontosperre.
- **Hintergrunddienst in der API** (stündlich, kurz nach dem Start, `Deletion:Interval` nur kürzer zulässig) statt eines Befehls, den der Betrieb einrichten müsste: Ein Betrieb ohne Zeitplan löschte sonst nie. Der Betrieb bekommt nur einen **Prüfbefehl** (`account-deletions-check`).
- **Antrag und Löschung in der Sperre der Verwaltung** (`ExclusiveAsync`): So schützt dieselbe Zeilen- und Transaktionssperre, die schon Rollen und Sperren ordnet, auch den **letzten Administrator** bei gleichzeitigen Anträgen. Ein Konto in der Löschfrist zählt nicht als aktiver Administrator. Beim Fälligwerden wird erneut geprüft.
- **Nachrichten:** Wartende Nachrichten an die Adresse werden **vor** dem Löschen aus der Wolverine-Eingangsbox entfernt (lesen, nach Empfänger filtern, einzeln löschen; gescheiterte über die Kennung). Der Verlauf ist eine eigene Tabelle ohne Fremdschlüssel, die ausdrücklich in derselben Transaktion gelöscht wird. Er entsteht in einem **eigenen Folgeschritt** nach der Zustellung (`RecordMessageHistory`): Scheitert das Vermerken, sieht das nur das Log, und die Nachricht wird nie erneut versendet.
- **Export per Projektion:** Die Datenbank wird nur mit `Select` auf die erlaubten Felder gelesen; das Dokument hat keinen Platz für Hash, Schlüssel, Codes, Stempel oder fremde Kennungen. Die Antwort ist `no-store` und eine Datei.
- **Starke Anmeldung nur, wo es sie geben kann:** Hat das Konto Passkey oder 2FA, muss die frische Anmeldung stark sein; ein Konto nur mit Passwort kann nie stark angemeldet sein, dort genügt die frische.

## Verworfen
Löschen sofort (Missbrauch und Versehen sind endgültig); Zeitplan als Befehl des Betriebs (Löschung bliebe ohne Einrichtung aus); eigene Tabelle für die Löschfrist (ein Zustand, der mit dem Konto verschwindet, gehört ans Konto); gespeicherter Hash des Widerrufslinks (ein weiteres Geheimnis in der Datenbank); Anonymisieren statt Löschen (nicht beauftragt).

## Folgen und Grenzen
Sicherungen enthalten gelöschte Konten bis zum Ablauf ihrer Frist; nach einer Wiederherstellung kommen seitdem gelöschte Konten zurück und müssen erneut gelöscht werden (kein Befehl). Der Nachrichtenverlauf ist nicht begrenzt. Das Admin-Protokoll behält Kennungen. Die Löschung geschieht bis zu eine Stunde nach der Fälligkeit.
