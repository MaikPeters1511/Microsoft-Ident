import { Injectable, effect, inject, untracked } from '@angular/core';
import { AuthApi } from './auth-api';
import { AppLanguage, AppTheme, PreferencesService } from './preferences.service';
import { SessionService } from './session.service';

/** Das Konto hat Vorrang vor der lokalen Wahl; angemeldet werden Änderungen dort gespeichert. */
@Injectable({ providedIn: 'root' })
export class AccountPreferences {
  private readonly preferences = inject(PreferencesService);
  private readonly sessions = inject(SessionService);
  private readonly api = inject(AuthApi);

  constructor() {
    effect(() => {
      const session = this.sessions.session();
      if (!session) return;
      untracked(() => {
        this.preferences.setLanguage(session.language);
        this.preferences.setTheme(session.theme);
      });
    });
  }

  setLanguage(language: AppLanguage): void {
    this.preferences.setLanguage(language);
    this.save();
  }

  setTheme(theme: AppTheme): void {
    this.preferences.setTheme(theme);
    this.save();
  }

  private save(): void {
    if (!this.sessions.session()) return;
    const choice = { language: this.preferences.language(), theme: this.preferences.theme() };
    this.sessions.update(choice);
    // Scheitert das Speichern, gilt die Wahl trotzdem lokal; 401 behandelt der Interceptor.
    this.api.put('/api/profile/preferences', choice).subscribe({ error: () => this.sessions.load().subscribe() });
  }
}
