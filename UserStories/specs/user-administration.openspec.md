# Capability: user-administration

> Dauerhafte Spec. Sie enthält die abgenommenen Requirements; Änderungen kommen als neue Change-Spec nach `UserStories/`.
> Quelle: [account-authentication](../archive/2026-11-28-account-authentication.openspec.md), abgenommen am 2026-11-28. Von den [manuellen Prüfungen](../../docs/manual-tests.md) war dabei nur P1 bestanden; die übrigen sind offen.
> Anmeldung und Konten stehen in [account-authentication](account-authentication.openspec.md).

**Begriffe:** siehe [account-authentication](account-authentication.openspec.md).

## Requirements

#### Requirement: Rollen
Das System SHALL die festen Rollen Benutzer und Administrator führen. Jedes Konto MUST die Rolle Benutzer besitzen. Änderungen an Rollen MUST für laufende Sitzungen innerhalb von 1 Minute wirken. Der erste Administrator MUST per Konfiguration über seine E-Mail-Adresse bestimmt werden. Die Rolle wird beim Start der Anwendung vergeben, nur an ein bestätigtes, nicht gesperrtes Konto mit Passkey oder 2FA und nur, solange kein Administrator existiert. Bei dieser Vergabe MUST eine Nachricht mit den vorhandenen Anmeldeverfahren an das Konto gehen. Ein Standard-Administratorpasswort MUST NOT existieren.

##### Scenario: Neues Konto erhält Standardrolle
- **WHEN** ein Konto entsteht
- **THEN** besitzt es nur die Rolle Benutzer

##### Scenario: Ersten Administrator bestimmen
- **GIVEN** es gibt keinen Administrator, und das konfigurierte Konto ist bestätigt und hat einen zweiten Faktor
- **WHEN** die Anwendung startet
- **THEN** erhält es die Rolle Administrator

##### Scenario: Nachricht an den ersten Administrator
- **GIVEN** es gibt keinen Administrator, und das konfigurierte Konto ist bestätigt und hat einen zweiten Faktor
- **WHEN** die Anwendung startet
- **THEN** erhält das Konto eine Nachricht, die seine Anmeldeverfahren nennt

##### Scenario: Erster Administrator ohne zweiten Faktor
- **GIVEN** das konfigurierte Konto ist bestätigt, hat aber weder Passkey noch 2FA
- **WHEN** die Anwendung startet
- **THEN** erhält es die Rolle nicht

##### Scenario: Konfiguration nach der Ersteinrichtung
- **GIVEN** es existiert bereits ein Administrator
- **WHEN** die Anwendung mit einem anderen, vollständig eingerichteten Konto unter der konfigurierten Adresse startet
- **THEN** erhält es die Rolle Administrator nicht

#### Requirement: Zugriff auf die Administration
Das System SHALL Admin-Funktionen nur Administratoren mit starker Anmeldung gewähren (Passkey oder Passwort mit zweitem Faktor). Die Prüfung MUST serverseitig erfolgen.

##### Scenario: Benutzer ohne Admin-Rolle
- **GIVEN** eine Sitzung ohne Rolle Administrator
- **WHEN** eine Admin-Funktion aufgerufen wird
- **THEN** wird der Zugriff verweigert und keine Daten ausgeliefert

##### Scenario: Administrator ohne starke Anmeldung
- **GIVEN** ein Administrator, der sich nur mit Passwort angemeldet hat
- **WHEN** er die Administration öffnet
- **THEN** wird der Zugriff verweigert
- **AND** er wird aufgefordert, 2FA oder einen Passkey einzurichten und sich damit anzumelden

#### Requirement: Benutzerverwaltung
Das System SHALL Administratoren eine seitenweise Kontoliste mit Suche nach E-Mail oder Anzeigename sowie eine Detailansicht mit Bestätigungsstatus, Rollen, 2FA-Status, Anzahl der Passkeys und Sperren bieten. Geheimnisse wie Passwort-Hashes, 2FA-Schlüssel, Wiederherstellungscodes oder Passkey-Schlüssel MUST NOT ausgeliefert werden.

##### Scenario: Konto suchen
- **GIVEN** mehrere Konten
- **WHEN** der Administrator nach einem Teil einer Adresse sucht
- **THEN** sieht er seitenweise die passenden Konten

##### Scenario: Kontodetails ansehen
- **WHEN** der Administrator ein Konto öffnet
- **THEN** sieht er Status und Rollen, aber keine Geheimnisse

#### Requirement: Administrative Aktionen
Das System SHALL Administratoren ermöglichen, die Rolle Administrator zu vergeben und zu entziehen, Konten administrativ zu sperren und zu entsperren (hebt auch eine automatische Sperre auf), die 2FA eines Kontos zurückzusetzen und die Bestätigungsnachricht erneut zu senden. Diese Aktionen MUST eine höchstens 5 Minuten alte Anmeldung verlangen (Ausnahme: erneutes Senden), den Betroffenen benachrichtigen und mit Akteur, Ziel, Aktion und Zeitpunkt protokolliert werden. Administratoren MUST NOT sich selbst sperren, sich die Rolle entziehen oder ihre eigene 2FA über die Administration zurücksetzen. Mindestens ein bestätigter, nicht gesperrter Administrator MUST erhalten bleiben, auch bei gleichzeitigen Änderungen. Die Rolle Administrator MUST nur an Konten mit Passkey oder 2FA vergeben werden. Mit der Vergabe MUST alle Sitzungen des Kontos enden, und die Nachricht MUST die vorhandenen Anmeldeverfahren nennen. Die 2FA eines Administrators ohne Passkey MUST NOT zurückgesetzt werden.

##### Scenario: Rolle vergeben
- **WHEN** ein Administrator einem bestätigten Konto die Rolle Administrator gibt
- **THEN** besitzt es die Rolle und die Aktion ist protokolliert

##### Scenario: Rolle ohne zweiten Faktor
- **GIVEN** ein bestätigtes Konto ohne Passkey und ohne 2FA
- **WHEN** ein Administrator ihm die Rolle geben will
- **THEN** wird dies mit Begründung abgelehnt

##### Scenario: Beförderung beendet Sitzungen
- **GIVEN** ein angemeldetes Konto mit Passkey
- **WHEN** es die Rolle Administrator erhält
- **THEN** enden seine Sitzungen
- **AND** die Nachricht nennt seine Anmeldeverfahren

##### Scenario: 2FA eines Administrators ohne Passkey zurücksetzen
- **GIVEN** ein anderer Administrator mit 2FA und ohne Passkey
- **WHEN** ein Administrator dessen 2FA zurücksetzen will
- **THEN** wird dies abgelehnt, bis die Rolle entzogen ist

##### Scenario: Konto sperren
- **WHEN** ein Administrator ein anderes Konto sperrt
- **THEN** enden dessen Sitzungen innerhalb von 1 Minute
- **AND** weder Passwort noch Passkey ermöglichen eine Anmeldung

##### Scenario: Sperre übersteht Wiederherstellung
- **GIVEN** ein administrativ gesperrtes Konto
- **WHEN** sein Passwort zurückgesetzt wird
- **THEN** bleibt es gesperrt

##### Scenario: Konto entsperren
- **GIVEN** ein gesperrtes Konto
- **WHEN** ein Administrator es entsperrt
- **THEN** kann sich der Inhaber wieder anmelden

##### Scenario: 2FA zurücksetzen
- **GIVEN** ein Konto, dessen Inhaber den zweiten Faktor verloren hat
- **WHEN** ein Administrator die 2FA zurücksetzt
- **THEN** sind 2FA und Wiederherstellungscodes entfernt, Sitzungen beendet und der Inhaber benachrichtigt

##### Scenario: Aktion gegen sich selbst
- **WHEN** ein Administrator sich selbst sperren, die Rolle entziehen oder seine 2FA über die Administration zurücksetzen will
- **THEN** wird die Aktion abgelehnt

##### Scenario: Letzter Administrator
- **GIVEN** zwei Administratoren
- **WHEN** beide sich gleichzeitig gegenseitig die Rolle entziehen
- **THEN** bleibt mindestens ein Administrator erhalten

#### Requirement: Schutz der Anmeldeverfahren von Administratoren
Besitzt ein Administratorkonto einen Passkey oder 2FA, MUST das Hinzufügen und Löschen von Passkeys sowie jede Änderung an 2FA eine starke Anmeldung verlangen. Ein Administrator MUST NOT seinen letzten Passkey ohne aktive 2FA löschen oder seine 2FA ohne vorhandenen Passkey deaktivieren, auch nicht bei gleichzeitigen Anfragen.

##### Scenario: Passwort allein ändert keine Anmeldeverfahren
- **GIVEN** ein Administrator mit Passkey, der nur mit Passwort angemeldet ist
- **WHEN** er Passkeys oder 2FA ändern will
- **THEN** wird dies abgelehnt und nichts verändert

##### Scenario: Letzter zweiter Faktor eines Administrators
- **GIVEN** ein stark angemeldeter Administrator mit genau einem Faktor
- **WHEN** er diesen entfernen will
- **THEN** wird dies mit Begründung abgelehnt
