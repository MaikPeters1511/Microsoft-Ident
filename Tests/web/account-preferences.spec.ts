import { HttpTestingController } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { AccountPreferences } from '../../src/web/src/app/core/account-preferences';
import { PreferencesService } from '../../src/web/src/app/core/preferences.service';
import { SessionService } from '../../src/web/src/app/core/session.service';
import { expectPost, setup } from './testing';

describe('Kontoeinstellungen', () => {
  beforeEach(() => {
    setup();
    document.documentElement.removeAttribute('data-bs-theme');
  });
  afterEach(() => vi.restoreAllMocks());

  const http = () => TestBed.inject(HttpTestingController);

  function signIn(language: string, theme: string, colorTheme?: string) {
    TestBed.inject(SessionService).load().subscribe();
    http().expectOne('/api/auth/me')
      .flush({ email: 'a@example.test', displayName: null, language, theme, colorTheme });
    TestBed.tick();
  }

  it('Sprache und Theme folgen dem Konto', () => {
    const preferences = TestBed.inject(PreferencesService);
    preferences.setLanguage('de');
    preferences.setTheme('light');
    TestBed.inject(AccountPreferences);

    signIn('en', 'dark');

    expect(preferences.language()).toBe('en');
    expect(preferences.theme()).toBe('dark');
    expect(document.documentElement.getAttribute('data-bs-theme')).toBe('dark');
  });

  it('speichert eine Änderung angemeldet im Konto und behält sie', () => {
    const account = TestBed.inject(AccountPreferences);
    signIn('de', 'system');

    account.setTheme('dark');
    const request = expectPost(http(), '/api/profile/preferences');
    expect(request.request.method).toBe('PUT');
    expect(request.request.body).toEqual({ language: 'de', theme: 'dark', colorTheme: 'aurora' });
    request.flush(null, { status: 204, statusText: 'No Content' });
    TestBed.tick();

    expect(TestBed.inject(PreferencesService).theme()).toBe('dark');
    expect(TestBed.inject(SessionService).session()?.theme).toBe('dark');
  });

  it('Das Theme des Kontos hat Vorrang vor der lokalen Wahl', () => {
    const preferences = TestBed.inject(PreferencesService);
    preferences.setColorTheme('forest');
    TestBed.inject(AccountPreferences);

    signIn('de', 'system', 'berry');

    expect(preferences.colorTheme()).toBe('berry');
  });

  it.each([undefined, 'neon'])('behält die lokale Wahl, wenn das Konto %s liefert', (fromAccount) => {
    const preferences = TestBed.inject(PreferencesService);
    preferences.setColorTheme('forest');
    TestBed.inject(AccountPreferences);

    signIn('de', 'system', fromAccount);

    expect(preferences.colorTheme()).toBe('forest');
  });

  it('speichert ein gewähltes Theme im Konto', () => {
    const account = TestBed.inject(AccountPreferences);
    signIn('de', 'system', 'aurora');

    account.setColorTheme('sunset');

    const request = expectPost(http(), '/api/profile/preferences');
    expect(request.request.body).toEqual({ language: 'de', theme: 'system', colorTheme: 'sunset' });
    expect(TestBed.inject(SessionService).session()?.colorTheme).toBe('sunset');
  });

  it('sendet anonym nichts', () => {
    const account = TestBed.inject(AccountPreferences);

    account.setLanguage('en');

    http().expectNone('/api/auth/antiforgery');
    expect(TestBed.inject(PreferencesService).language()).toBe('en');
  });
});
