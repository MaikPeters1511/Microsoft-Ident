import { TestBed } from '@angular/core/testing';
import { routes } from '../../src/web/src/app/app.routes';
import { authGuard } from '../../src/web/src/app/core/auth.guard';
import { PreferencesService } from '../../src/web/src/app/core/preferences.service';
import { SessionService } from '../../src/web/src/app/core/session.service';
import { SettingsPage } from '../../src/web/src/app/features/settings/settings.page';
import { expectPost, render, setup } from './testing';

describe('Einstellungsseite', () => {
  beforeEach(() => {
    setup();
    document.documentElement.removeAttribute('data-bs-theme');
  });
  afterEach(() => {
    document.body.replaceChildren();
    vi.restoreAllMocks();
  });

  const radios = (element: HTMLElement, name: string) =>
    [...element.querySelectorAll<HTMLInputElement>(`input[type="radio"][name="${name}"]`)];
  const checked = (element: HTMLElement, name: string) => radios(element, name).find((r) => r.checked)?.value;
  const nameOf = (input: HTMLInputElement) => input.closest('label')!.textContent!;

  it('ist nur mit Anmeldung erreichbar und hat einen Titel', () => {
    const route = routes.find((r) => r.path === 'settings');

    expect(route?.canActivate).toEqual([authGuard]);
    expect(route?.title).toBe('settings.title');
  });

  it('zeigt Themes und Darstellungen und kennzeichnet die aktive Wahl', async () => {
    const { element, http } = await render(SettingsPage);

    expect(element.querySelectorAll('h1').length).toBe(1);
    expect(radios(element, 'colorTheme').map((r) => r.value))
      .toEqual(['aurora', 'slate', 'forest', 'sunset', 'berry', 'contrast']);
    expect(radios(element, 'appearance').map((r) => r.value)).toEqual(['system', 'light', 'dark']);
    expect(checked(element, 'colorTheme')).toBe('aurora');
    expect(checked(element, 'appearance')).toBe('system');
    http.expectNone('/api/auth/antiforgery');
  });

  it('benennt jede Wahl und gruppiert sie mit Überschrift', async () => {
    const { element } = await render(SettingsPage);

    const groups = [...element.querySelectorAll('fieldset')];
    expect(groups.map((g) => g.querySelector('legend')!.textContent!.trim())).toEqual(['Darstellung', 'Theme']);
    expect(radios(element, 'colorTheme').map(nameOf).join('|'))
      .toMatch(/Aurora.*Schiefer.*Wald.*Abendrot.*Beere.*Kontrast/s);
  });

  // Die Vorschau zeigt die echten Farben des Themes; für Hilfstechnik ist sie Schmuck.
  it('zeigt zu jedem Theme eine Vorschau mit dessen Farben', async () => {
    const { element } = await render(SettingsPage);

    const previews = [...element.querySelectorAll('.theme-preview')];
    expect(previews.map((p) => p.getAttribute('data-theme')))
      .toEqual(['aurora', 'slate', 'forest', 'sunset', 'berry', 'contrast']);
    expect(previews.every((p) => p.getAttribute('aria-hidden') === 'true')).toBe(true);
    expect(previews.every((p) => !p.querySelector('button, a, input'))).toBe(true);
  });

  it('wendet eine Wahl sofort an, ohne Anmeldung nur im Browser', async () => {
    const { fixture, element, http } = await render(SettingsPage);

    radios(element, 'colorTheme')[2].click();
    radios(element, 'appearance')[2].click();
    await fixture.whenStable();

    expect(TestBed.inject(PreferencesService).colorTheme()).toBe('forest');
    expect(TestBed.inject(PreferencesService).theme()).toBe('dark');
    expect(document.documentElement.getAttribute('data-theme')).toBe('forest');
    expect(checked(element, 'colorTheme')).toBe('forest');
    http.expectNone('/api/auth/antiforgery');
  });

  it('speichert angemeldet im Konto', async () => {
    const { fixture, element, http } = await render(SettingsPage);
    TestBed.inject(SessionService).load().subscribe();
    http.expectOne('/api/auth/me').flush({ email: 'a@example.test', language: 'de', theme: 'system', colorTheme: 'slate' });
    TestBed.tick();
    await fixture.whenStable();
    expect(checked(element, 'colorTheme')).toBe('slate');

    radios(element, 'colorTheme')[4].click();

    expect(expectPost(http, '/api/profile/preferences').request.body)
      .toEqual({ language: 'de', theme: 'system', colorTheme: 'berry' });
  });
});
