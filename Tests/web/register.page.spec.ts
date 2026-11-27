import { TestBed } from '@angular/core/testing';
import { PreferencesService } from '../../src/web/src/app/core/preferences.service';
import { RegisterPage } from '../../src/web/src/app/features/registration/register.page';
import { expectPost, render, setup, submit, type } from './testing';

describe('RegisterPage', () => {
  beforeEach(setup);
  afterEach(() => {
    document.body.replaceChildren();
    vi.restoreAllMocks();
  });

  async function filled(email = 'maria@example.test', password = 'ein-langes-passwort') {
    const page = await render(RegisterPage);
    await type(page.fixture, '#email', email);
    await type(page.fixture, '#password', password);
    return page;
  }

  it('hat genau eine Überschrift und passende autocomplete-Werte', async () => {
    const { element } = await render(RegisterPage);

    expect(element.querySelectorAll('h1').length).toBe(1);
    expect(element.querySelector('#email')?.getAttribute('autocomplete')).toBe('email');
    expect(element.querySelector('#password')?.getAttribute('autocomplete')).toBe('new-password');
  });

  it('sendet ein leeres Formular nicht, ordnet Fehler zu und fokussiert das erste Feld', async () => {
    const { fixture, element, http } = await render(RegisterPage);

    await submit(fixture);

    http.expectNone('/api/auth/antiforgery');
    for (const id of ['email', 'password']) {
      const input = element.querySelector(`#${id}`)!;
      expect(input.getAttribute('aria-invalid')).toBe('true');
      expect(element.querySelector(`#${input.getAttribute('aria-describedby')}`)?.textContent?.trim()).toBeTruthy();
    }
    expect(document.activeElement?.id).toBe('email');
  });

  it('sendet ein zu kurzes Passwort nicht', async () => {
    const { fixture, element, http } = await filled('maria@example.test', 'zu-kurz');

    await submit(fixture);

    http.expectNone('/api/auth/antiforgery');
    expect(element.querySelector('#password')?.getAttribute('aria-invalid')).toBe('true');
  });

  it('sendet Sprache und Theme mit und zeigt danach den Postfach-Hinweis', async () => {
    const { fixture, element, http } = await filled();
    TestBed.inject(PreferencesService).setTheme('dark');
    TestBed.inject(PreferencesService).setColorTheme('sunset');

    await submit(fixture);
    const request = expectPost(http, '/api/auth/register');
    expect(request.request.body).toEqual({
      email: 'maria@example.test', password: 'ein-langes-passwort', language: 'de', theme: 'dark', colorTheme: 'sunset',
    });
    request.flush(null, { status: 202, statusText: 'Accepted' });
    await fixture.whenStable();

    expect(element.querySelector('[role="status"]')?.textContent).toContain('Prüfe dein Postfach');
    expect(document.activeElement?.tagName).toBe('H1');
  });

  it('kann die Nachricht erneut anfordern', async () => {
    const { fixture, element, http } = await filled();
    await submit(fixture);
    expectPost(http, '/api/auth/register').flush(null, { status: 202, statusText: 'Accepted' });
    await fixture.whenStable();

    element.querySelector<HTMLButtonElement>('[data-test="resend"]')!.click();
    const request = expectPost(http, '/api/auth/resend-confirmation');
    expect(request.request.body).toEqual({ email: 'maria@example.test' });
    request.flush(null, { status: 202, statusText: 'Accepted' });
    await fixture.whenStable();

    expect(element.textContent).toContain('erneut gesendet');
  });

  it.each([
    [400, { errors: { errors: ['password.invalid'] } }, 'Dieses Passwort ist nicht zulässig'],
    [429, null, 'Zu viele Anfragen'],
    [500, null, 'Etwas ist schiefgelaufen'],
  ])('zeigt bei Status %i eine verständliche Meldung', async (status, body, message) => {
    const { fixture, element, http } = await filled();

    await submit(fixture);
    expectPost(http, '/api/auth/register').flush(body, { status, statusText: 'x' });
    await fixture.whenStable();

    expect(element.querySelector('[role="alert"]')?.textContent).toContain(message);
  });

  it('sperrt den Button während der Anfrage', async () => {
    const { fixture, element } = await filled();

    await submit(fixture);

    expect(element.querySelector<HTMLButtonElement>('button[type="submit"]')!.disabled).toBe(true);
  });
});
