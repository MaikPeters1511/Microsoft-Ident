import { TestBed } from '@angular/core/testing';
import { Router, TitleStrategy, provideRouter } from '@angular/router';
import { routes } from '../../src/web/src/app/app.routes';
import { PreferencesService } from '../../src/web/src/app/core/preferences.service';
import { TranslatedTitleStrategy } from '../../src/web/src/app/core/translated-title.strategy';
import { setup } from './testing';

describe('Seitentitel', () => {
  beforeEach(() => {
    setup();
    TestBed.configureTestingModule({
      providers: [provideRouter(routes), { provide: TitleStrategy, useExisting: TranslatedTitleStrategy }],
    });
  });
  afterEach(() => vi.restoreAllMocks());

  it('benennt die Seite in der aktiven Sprache', async () => {
    await TestBed.inject(Router).navigateByUrl('/forgot-password');
    expect(document.title).toBe('Passwort vergessen – App');

    TestBed.inject(PreferencesService).setLanguage('en');
    expect(document.title).toBe('Forgot password – App');
  });

  it('hat für jede Route einen eigenen Titel', () => {
    // Reine Weiterleitungen zeigen nie eine Seite.
    const pages = routes.filter((route) => route.loadComponent);
    const titles = pages.map((route) => route.title);
    expect(pages.length).toBe(routes.length - 1);
    expect(titles.every((title) => typeof title === 'string')).toBe(true);
    expect(new Set(titles).size).toBe(pages.length);
  });
});
