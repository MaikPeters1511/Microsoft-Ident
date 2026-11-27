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
