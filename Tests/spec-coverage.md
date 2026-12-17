# Abdeckung der Spec-Scenarios

Scenarios mit gleichnamigem Reqnroll-Scenario in `Tests/Specs/Features` stehen hier nicht.

| Scenario | Datei | Test |
|---|---|---|
| Anfrage ohne Schutz gegen Fälschung | `Tests/Api.Tests/RequestProtectionTests.cs` | `Post_WithoutAntiforgeryToken_IsRejected` |
| Zu viele Anfragen | `Tests/Api.Tests/RequestProtectionTests.cs` | `AnonymousAuthRequests_AboveLimit_AreRejected` |
| Anmeldung liegt zu lange zurück | `Tests/Api.Tests/RecentAuthenticationTests.cs` | `SensitiveChange_WithOldSignIn_RequiresReauthentication` |
| Gerät ohne Passkey-Unterstützung | `Tests/web/passkey-sign-in.spec.ts` | `Gerät ohne Passkey-Unterstützung` |
| Sprache als Besucher wechseln | `Tests/E2E/PreferenceTests.cs` | `LanguageAndTheme_ApplyImmediately_AndSurviveReload` |
| Theme wechseln | `Tests/E2E/PreferenceTests.cs` | `LanguageAndTheme_ApplyImmediately_AndSurviveReload` |
| Systemeinstellung folgen | `Tests/E2E/PreferenceTests.cs` | `SystemTheme_FollowsTheOperatingSystem` |
| Konfiguration nach der Ersteinrichtung | `Tests/Application.Tests/AdministrationTests.cs` | `WithExistingAdministrator_ConfigurationHasNoEffect` |
| Registrierung und Anmeldung per Tastatur | `Tests/E2E/KeyboardTests.cs` | `RegisterAndSignIn_ByKeyboardOnly` |
| Erster Administrator ohne zweiten Faktor | `Tests/Application.Tests/AdministrationTests.cs` | `InitialAdministrator_NeedsASecondFactor` |
| Startseite ohne Anmeldung | `Tests/web/start-page.spec.ts` | `Startseite ohne Anmeldung` |
| Startseite mit Anmeldung | `Tests/web/start-page.spec.ts` | `Startseite mit Anmeldung` |
| Aktive Seite in der Navigation | `Tests/web/app.spec.ts` | `Aktive Seite in der Navigation` |
| Bewegung endet von selbst | `Tests/E2E/MotionTests.cs` | `Motion_EndsWithinFiveSeconds` |
| Bewegung reduzieren | `Tests/E2E/MotionTests.cs` | `ReducedMotion_ShowsNoAnimation` |
| Einstellungsseite nur mit Anmeldung | `Tests/E2E/ThemeTests.cs` | `Settings_RequireSignIn` |
| Theme per Tastatur wählen | `Tests/E2E/ThemeTests.cs` | `Theme_CanBeChosen_ByKeyboardOnly` |
| Theme wählen | `Tests/E2E/ThemeTests.cs` | `ChosenTheme_AppliesAtOnce_AndSurvivesReload` |
| Theme und Darstellung sind unabhängig | `Tests/E2E/ThemeTests.cs` | `ThemeAndAppearance_AreIndependent` |
| Jedes Theme ist lesbar | `Tests/E2E/ThemeTests.cs` | `EveryTheme_IsReadable` |
| Nordlicht beim Anmelden und Registrieren | `Tests/E2E/AuroraTests.cs` | `Aurora_AppearsOnSignInAndRegistration` |
| Ruhiges Theme ohne Nordlicht | `Tests/E2E/AuroraTests.cs` | `CalmThemes_ShowNoAurora` |
| Nordlicht folgt Theme und Darstellung | `Tests/E2E/AuroraTests.cs` | `Aurora_FollowsThemeAndAppearance` |
| Nordlicht kommt zur Ruhe | `Tests/E2E/AuroraTests.cs` | `Aurora_ComesToRest` |
| Nordlicht bei reduzierter Bewegung | `Tests/E2E/AuroraTests.cs` | `ReducedMotion_ShowsStillImage` |
| Nordlicht endet beim Verlassen der Seite | `Tests/E2E/AuroraTests.cs` | `LeavingThePage_ReleasesTheAurora` |
| Gerät ohne Grafikunterstützung | `Tests/E2E/AuroraTests.cs` | `WithoutWebGl_SignInStillWorks` |
| Grafikverbindung geht verloren | `Tests/E2E/AuroraTests.cs` | `LostContext_ShowsTheUsualBackground` |
| Abgelehnte Anmeldung verrät das richtige Passwort nicht | `Tests/Application.Tests/AttemptSlotTests.cs` | `DeniedSignIn_FillsTheSlot_WithRightAndWrongPassword` |
| Anwendung im Zielbetrieb starten | `Tests/Deployment/StackTests.cs` | `Start_AccountCanBeCreatedConfirmedAndSignedIn` |
| Von außen ist nur der Eingang erreichbar | `Tests/Deployment/StackTests.cs` | `OnlyTheEntryIsReachable` |
| Anfrage ohne Verschlüsselung | `Tests/Deployment/StackTests.cs` | `PlainRequest_IsRedirected` |
| Daten überstehen neu erstellte Container | `Tests/Deployment/StackTests.cs` | `AccountWithTwoFactor_SurvivesNewContainers` |
| Schema vor dem ersten Start anlegen | `Tests/Deployment/StackTests.cs` | `SchemaIsApplied_BeforeTheApiStarts` |
| Aktualisierung des Schemas scheitert | `Tests/Deployment/StackTests.cs` | `FailedSchemaStep_KeepsTheApiStopped` |
| Selbst angegebene Besucheradresse | `Tests/Deployment/StackTests.cs` | `SpoofedVisitorAddress_DoesNotLiftTheLimit` |
| Datenbank ist nicht erreichbar | `Tests/Deployment/StackTests.cs` | `StoppedDatabase_MakesTheApiNotReady` |
| Versand mit Anmeldung am Mailserver | `Tests/Deployment/MailTests.cs` | `Mail_IsDelivered_WithEncryptionAndSignIn` |
| Mailserver ohne Verschlüsselung | `Tests/Deployment/MailTests.cs` | `ServerWithoutEncryption_GetsNothing` |
| Widerrufenes Zertifikat des Mailservers | `Tests/Deployment/MailTests.cs` | `RevokedCertificate_GetsNothing` |
| Sperrliste ist nicht abrufbar | `Tests/Deployment/MailTests.cs` | `MissingRevocationList_GetsNothing` |
| Falsche Zugangsdaten zum Mailserver | `Tests/Deployment/MailTests.cs` | `WrongCredentials_AreLoggedWithoutPassword` |
| Pflichteinstellung fehlt | `Tests/Api.Tests/ProductionSettingsTests.cs` | `MissingSettings_StopTheStart` |
| IP-Adresse als öffentliche Adresse | `Tests/Api.Tests/ProductionSettingsTests.cs` | `IpAddress_StopsTheStart` |
| Passkey-Domain passt nicht zur Adresse | `Tests/Api.Tests/ProductionSettingsTests.cs` | `ForeignPasskeyDomain_StopsTheStart` |
| Unvollständige Zugangsdaten zum Mailserver | `Tests/Api.Tests/ProductionSettingsTests.cs` | `IncompleteMailCredentials_StopTheStart` |
| Begrenzung gilt je Besucher | `Tests/Api.Tests/ForwardedAddressTests.cs` | `Limit_CountsPerVisitor` |
| Schlüssel liegen verschlüsselt vor | `Tests/Deployment/HardeningTests.cs` | `StoredKeys_AreEncrypted` |
| Zertifikat wechseln | `Tests/Deployment/HardeningTests.cs` | `ChangedCertificate_KeepsTwoFactorUsable` |
| Passendes Zertifikat fehlt | `Tests/Deployment/HardeningTests.cs` | `MissingCertificate_StopsTheApi_WithoutNewKeys` |
| Antworten tragen die Schutzangaben | `Tests/Deployment/HeaderTests.cs` | `EveryResponse_CarriesTheProtectionOnce` |
| Oberfläche funktioniert unter der Richtlinie | `Tests/Deployment/BrowserTests.cs` | `Interface_WorksUnderThePolicy` |
| Eingeschleustes Skript | `Tests/Deployment/BrowserTests.cs` | `InjectedScript_DoesNotRun` |
| Einbetten in eine fremde Seite | `Tests/Deployment/BrowserTests.cs` | `ForeignPage_CannotFrameTheApplication` |
| API kann das Schema nicht ändern | `Tests/Deployment/DatabaseTests.cs` | `ApiAccount_CannotChangeTheSchema` |
| Admin-Protokoll lässt sich nur ergänzen | `Tests/Deployment/DatabaseTests.cs` | `AdminAudit_CanOnlyBeAppended` |
| Anwendung arbeitet mit eingeschränkten Rechten | `Tests/Deployment/DatabaseTests.cs` | `Application_WorksWithRestrictedRights` |
| Verbindung ist verschlüsselt | `Tests/Deployment/DatabaseTests.cs` | `Connections_AreEncrypted` |
| Unverschlüsselte Verbindung | `Tests/Deployment/DatabaseTests.cs` | `PlainConnection_IsRejected` |
| Fremdes Zertifikat der Datenbank | `Tests/Deployment/DatabaseTests.cs` | `ForeignDatabaseCertificate_KeepsTheApiStopped` |
| Container laufen eingeschränkt | `Tests/Deployment/HardeningTests.cs` | `Containers_RunRestricted` |
| Datenbankverbindung ohne Prüfung | `Tests/Api.Tests/ProductionSettingsTests.cs` | `UnverifiedDatabaseConnection_StopsTheStart` |
| Neustart bei offener Nachricht | `Tests/Deployment/DeliveryTests.cs` | `Restart_DeliversOpenMail` |
| Mailserver nimmt vorübergehend nicht an | `Tests/Deployment/DeliveryTests.cs` | `TransientRejection_IsDeliveredLater` |
| Mailserver lehnt die Nachricht endgültig ab | `Tests/Deployment/DeliveryTests.cs` | `RejectedRecipient_FailsAtOnce_AndTheCheckReportsIt` |
| Zustellung wird nach der Frist aufgegeben | `Tests/Application.Tests/AccountMailHandlerTests.cs` | `AfterTheWindow_DeliveryFails` |
| Zugestellte Nachricht bleibt nicht gespeichert | `Tests/Deployment/DeliveryTests.cs` | `DeliveredMail_IsRemovedWithinAnHour` |
| Gespeicherte Nachricht enthält kein Token | `Tests/Deployment/DeliveryTests.cs` | `StoredMails_ContainNoSecrets_AndTheDelayedLinkWorks` |
| Verzögerter Link funktioniert | `Tests/Deployment/DeliveryTests.cs` | `StoredMails_ContainNoSecrets_AndTheDelayedLinkWorks` |
| Anlass ist inzwischen entfallen | `Tests/Deployment/DeliveryTests.cs` | `ObsoleteConfirmation_IsNotSent` |
| Registrierung wird nicht gespeichert | `Tests/Deployment/DeliveryTests.cs` | `FailedRegistration_IsReported_WithoutAddressOrPassword` |
| Sperrende Anmeldung verrät das Konto nicht | `Tests/Application.Tests/LockoutMailTests.cs` | `SlowStorage_DoesNotDelayTheLockingSignIn` |
| Nichts zu melden | `Tests/Deployment/DeliveryTests.cs` | `NothingToReport_ExitsZero` |
| Gescheiterte Zustellung wird gemeldet | `Tests/Deployment/DeliveryTests.cs` | `RejectedRecipient_FailsAtOnce_AndTheCheckReportsIt` |
| Festhängende Nachricht wird gemeldet | `Tests/Application.Tests/DeliveryReportTests.cs` | `MailOpenForMoreThan15Minutes_IsReported` |
| Gescheiterte Registrierung wird gemeldet | `Tests/Deployment/DeliveryTests.cs` | `FailedRegistration_IsReported_WithoutAddressOrPassword` |
| Prüfung ist nicht möglich | `Tests/Api.Tests/DeliveryCommandTests.cs` | `WithoutDatabase_ExitsTwo` |
| Nach behobener Störung erneut zustellen | `Tests/Deployment/DeliveryTests.cs` | `Retry_AfterTheFix_Delivers` |
| Gescheitertes verwerfen | `Tests/Deployment/DeliveryTests.cs` | `Discard_RemovesFailures` |
| Gescheitertes läuft ab | `Tests/Deployment/DeliveryTests.cs` | `ExpiredFailures_AreDeleted` |
| Zustellung mit eingeschränkten Rechten | `Tests/Deployment/DeliveryTests.cs` | `DeliveryWorks_WithRestrictedRights` |
| Sicherung im laufenden Betrieb | `Tests/Deployment/BackupTests.cs` | `Backup_RunsWhileTheApplicationServes` |
| Das Konto der Sicherung kann nur lesen | `Tests/Deployment/BackupTests.cs` | `BackupAccount_CanOnlyRead` |
| Sicherung verrät ihren Inhalt nicht | `Tests/Deployment/BackupTests.cs` | `Backup_RevealsNothing` |
| Sicherung scheitert | `Tests/Deployment/BackupTests.cs` | `FailedBackup_LeavesEarlierOnes` |
| Schlüsselangaben für die Sicherung fehlen | `Tests/Deployment/BackupTests.cs` | `UnusableKeys_WriteNothing` |
| Fremde Sicherung wird abgelehnt | `Tests/Deployment/RestoreTests.cs` | `ForeignBackup_IsRejected` |
| Veränderte Sicherung wird abgelehnt | `Tests/Deployment/RestoreTests.cs` | `AlteredBackup_IsRejected` |
| Falscher privater Schlüssel | `Tests/Deployment/RestoreTests.cs` | `WrongDecryptionKey_IsRejected` |
| Anmeldung nach der Wiederherstellung | `Tests/Deployment/RestoreTests.cs` | `SignIn_WithTheSameSecondFactor_Works` |
| Passkey nach der Wiederherstellung | `Tests/Deployment/RestoreTests.cs` | `SignIn_WithThePasskey_Works` |
| Eingeschränkte Rechte nach der Wiederherstellung | `Tests/Deployment/RestoreTests.cs` | `RestoredRights_AreRestricted` |
| Ziel enthält schon Daten | `Tests/Deployment/RestoreTests.cs` | `TargetWithData_IsRejected_AndUnchanged` |
| Wiederherstellung bricht ab | `Tests/Deployment/RestoreTests.cs` | `AbortedRestore_KeepsTheApplicationStopped` |
| Alte Sitzung nach der Wiederherstellung | `Tests/Deployment/RestoreTests.cs` | `OldSession_IsNotSignedInAfterTheRestore` |
| Alter Link nach der Wiederherstellung | `Tests/Deployment/RestoreTests.cs` | `OldResetLink_IsRejectedAfterTheRestore` |
| Gesicherte Nachrichten werden nicht versendet | `Tests/Deployment/RestoreTests.cs` | `StoredMails_AreNotSentAfterTheRestore` |
| Abgelaufene Sicherungen werden gelöscht | `Tests/Deployment/BackupTests.cs` | `ExpiredBackups_AreDeleted` |
| Kein Aufräumen nach einem Fehlschlag | `Tests/Deployment/BackupTests.cs` | `FailedBackup_DeletesNothing` |
| Andere Dateien bleiben erhalten | `Tests/Deployment/BackupTests.cs` | `OtherFiles_AreKept` |
| Unzulässige Aufbewahrungsfrist | `Tests/Deployment/BackupTests.cs` | `InvalidRetention_DeletesAndWritesNothing` |
| Aktuelle Sicherung vorhanden | `Tests/Deployment/BackupTests.cs` | `CurrentBackup_PassesTheCheck` |
| Sicherung ist zu alt | `Tests/Deployment/BackupTests.cs` | `OldBackup_FailsTheCheck_EvenWhenItsFilesAreNew` |
| Noch keine Sicherung | `Tests/Deployment/BackupTests.cs` | `NoBackup_FailsTheCheck` |
| Neueste Sicherung ist nicht vertrauenswürdig | `Tests/Deployment/BackupTests.cs` | `UntrustedLatestBackup_FailsTheCheck` |
| Zielordner ist nicht erreichbar | `Tests/Deployment/BackupTests.cs` | `MissingFolder_MakesTheCheckImpossible` |
| Link aus einer E-Mail steht nicht im Protokoll | `Tests/Deployment/LogTests.cs` | `LinkTokens_AreNotLogged` |
| Fehlerhafte Anfrage mit Token | `Tests/Deployment/LogTests.cs` | `LinkTokens_AreNotLogged_WhenTheRequestFails` |
| Nicht erreichbare API bleibt sichtbar | `Tests/Deployment/LogTests.cs` | `UnreachableApi_IsStillReportedByTheEntry` |
| Neue Zeilen werden gesichert | `Tests/Deployment/LogExportTests.cs` | `NewLines_AreSavedWithoutGaps` |
| Gesicherte Protokolle sind nur für das ausführende Konto lesbar | `Tests/Deployment/LogExportTests.cs` | `SavedLogs_AreReadableOnlyByTheRunningAccount` |
| Sichern der Protokolle scheitert | `Tests/Deployment/LogExportTests.cs` | `FailedExport_IsCaughtUpByTheNextRun` |
| Ordner für die Protokolle fehlt | `Tests/Deployment/LogExportTests.cs` | `MissingLogFolder_IsNotCreated` |
| Zwei Läufe zur gleichen Zeit | `Tests/Deployment/LogExportTests.cs` | `SimultaneousRuns_LoseNothing` |
| Abgelaufene Protokolle werden gelöscht | `Tests/Deployment/LogExportTests.cs` | `ExpiredLogs_AreDeleted` |
| Nach gescheitertem Sichern bleiben alte Protokolle | `Tests/Deployment/LogExportTests.cs` | `FailedExport_DeletesNothing` |
| Fremde Dateien im Protokollordner | `Tests/Deployment/LogExportTests.cs` | `ForeignFiles_InTheLogFolder_AreKept` |
| Unzulässige Frist für Protokolle | `Tests/Deployment/LogExportTests.cs` | `InvalidLogRetention_WritesAndDeletesNothing` |
| Protokolle sind aktuell gesichert | `Tests/Deployment/LogExportTests.cs` | `RecentExport_PassesTheCheck` |
| Protokollsicherung ist überfällig | `Tests/Deployment/LogExportTests.cs` | `OverdueExport_FailsTheCheck` |
| Protokollsicherung lässt sich nicht prüfen | `Tests/Deployment/LogExportTests.cs` | `UncheckableExport_ExitsTwo` |
| Aktualisieren behält die Protokolle | `Tests/Deployment/LogExportTests.cs` | `Update_KeepsEarlierLines` |
| Ohne Protokollsicherung keine Aktualisierung | `Tests/Deployment/LogExportTests.cs` | `FailedExport_PreventsTheUpdate` |
| Erste Einrichtung | `Tests/Deployment/LogExportTests.cs` | `FirstSetup_StartsTheApplication` |
| Protokolle füllen den Datenträger nicht | `Tests/Deployment/LogExportTests.cs` | `EveryContainer_LimitsItsLogs` |
| Gleichzeitige Registrierung nennt die Adresse in keinem Protokoll | `Tests/Deployment/LogContentTests.cs` | `SimultaneousRegistrations_DoNotNameTheAddress` |
| Abläufe hinterlassen keine Geheimnisse | `Tests/Deployment/LogContentTests.cs` | `Flows_LeaveNoSecrets` |
| Jeder Befehl des Betriebs steht im Handbuch | `Tests/Domain.Tests/Repository/OperationsHandbookTests.cs` | `EveryOperationsCommand_IsDescribed` |
| Verweise im Handbuch stimmen | `Tests/Domain.Tests/Repository/OperationsHandbookTests.cs` | `EveryHandbookLink_LeadsSomewhere` |
| Rückfrage abbrechen | `Tests/web/sign-out-everywhere.spec.ts` | `Rückfrage abbrechen` |
| Betrieb beendet alle Sitzungen | `Tests/Deployment/SessionCommandStackTests.cs` | `EndAll_SignsEveryoneOut_AndNewSignInsWork` |
| Sitzungen lassen sich nicht beenden | `Tests/Api.Tests/SessionCommandTests.cs` | `WithoutDatabase_NothingIsEnded_AndExitsTwo` |
| Antrag ohne frische Anmeldung | `Tests/Api.Tests/RecentAuthenticationTests.cs` | `SensitiveChange_WithOldSignIn_RequiresReauthentication` |
| Zweiter Antrag verschiebt nichts | `Tests/Application.Tests/AccountDeletionTests.cs` | `SecondRequest_KeepsTheFirstDueDate` |
| Link steht nicht in gespeicherten Nachrichten | `Tests/Application.Tests/AccountDeletionTests.cs` | `Mail_Link_IsBuiltAtDelivery_AndNotStored` |
| Löschen scheitert | `Tests/Application.Tests/DeletionProcessingTests.cs` | `FailingDeletion_KeepsTheAccount_SendsNothing_AndIsRetried` |
| Log enthält keine Adresse | `Tests/Api.Tests/AccountDeletionServiceTests.cs` | `Log_NamesOnlyTheIdentifier_NeverAnAddress` |
| Letzter Administrator beantragt die Löschung | `Tests/Application.Tests/AccountDeletionTests.cs` | `LastAdministrator_IsRefused` |
| Zwei Administratoren beantragen gleichzeitig | `Tests/Application.Tests/AccountDeletionTests.cs` | `TwoAdministrators_RequestingTogether_LeaveOne` |
| Ein weiterer Administrator ist vorhanden | `Tests/Application.Tests/AccountDeletionTests.cs` | `AnotherAdministrator_AllowsTheRequest` |
| Der andere Administrator ist inzwischen weg | `Tests/Application.Tests/DeletionProcessingTests.cs` | `LastAdministrator_IsKept_AndReported` |
| Zugestellte Nachricht bleibt weiterhin nicht gespeichert | `Tests/Deployment/DeliveryTests.cs` | `DeliveredMail_IsRemovedWithinAnHour` |
| Vermerken scheitert | `Tests/Application.Tests/MessageHistoryTests.cs` | `FailingHistory_FailsOnlyItself_NeverTheDelivery` |
| Export ohne frische Anmeldung | `Tests/Api.Tests/RecentAuthenticationTests.cs` | `SensitiveChange_WithOldSignIn_RequiresReauthentication` |
| Zu viele Exporte | `Tests/Api.Tests/AccountExportRateLimitTests.cs` | `Export_IsRateLimited_LikeTheOtherAccountFunctions` |
| Keine überfälligen Löschungen | `Tests/Application.Tests/DeletionCheckTests.cs` | `OnlyRunningPeriods_AreHealthy` |
| Überfällige Löschung wird gemeldet | `Tests/Application.Tests/DeletionCheckTests.cs` | `OverdueDeletions_AreReported_WithCountAndAge` |
| Letzter Administrator wird gemeldet | `Tests/Deployment/DeletionCommandStackTests.cs` | `LastAdministrator_IsRefused_AndKept_WhenItsDeletionComesDue` |
| Prüfung der Löschungen ist nicht möglich | `Tests/Api.Tests/DeletionCommandTests.cs` | `WithoutDatabase_ExitsTwo_WithoutSecrets` |
| Rückfrage zum Löschen abbrechen | `Tests/web/account-deletion.spec.ts` | `Rückfrage zum Löschen abbrechen` |
