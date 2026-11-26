import { TestBed } from '@angular/core/testing';
import { ActivatedRoute, Router, convertToParamMap } from '@angular/router';
import { LoginPage } from '../../src/web/src/app/features/session/login.page';
import { expectPost, render, setup, submit, type } from './testing';

describe('LoginPage', () => {
  beforeEach(() => {
    setup();
    TestBed.overrideProvider(ActivatedRoute, {
      useValue: { snapshot: { queryParamMap: convertToParamMap({ returnUrl: '//evil.test' }) } },
    });
  });
  afterEach(() => {
    document.body.replaceChildren();
    vi.restoreAllMocks();
  });

  async function filled() {
    const page = await render(LoginPage);
    await type(page.fixture, '#email', 'a@example.test');
    await type(page.fixture, '#password', 'ein-langes-passwort');
    return page;
  }

  it('nutzt passende autocomplete-Werte', async () => {
    const { element } = await render(LoginPage);
    expect(element.querySelector('#email')?.getAttribute('autocomplete')).toBe('username webauthn');
    expect(element.querySelector('#password')?.getAttribute('autocomplete')).toBe('current-password');
  });

  it('sendet leere Felder nicht', async () => {
    const { fixture, element, http } = await render(LoginPage);
    await submit(fixture);
    http.expectNone('/api/auth/antiforgery');
    expect(element.querySelector('#email')?.getAttribute('aria-invalid')).toBe('true');
    expect(document.activeElement?.id).toBe('email');
  });

  it('navigiert nach Erfolg nur zu internen Zielen', async () => {
    const navigate = vi.spyOn(TestBed.inject(Router), 'navigateByUrl').mockResolvedValue(true);
    const { fixture, http } = await filled();

    await submit(fixture);
    expectPost(http, '/api/auth/login').flush(null, { status: 204, statusText: 'No Content' });
    http.expectOne('/api/auth/me').flush({ email: 'a@example.test' });
    await fixture.whenStable();

    expect(navigate).toHaveBeenCalledWith('/profile');
  });

  it.each([
    [401, 'E-Mail oder Passwort ist falsch, oder die Anmeldung ist vorübergehend gesperrt.'],
    [429, 'Zu viele Anfragen'],
    [500, 'Etwas ist schiefgelaufen'],
  ])('meldet Status %i verständlich und leert das Passwort', async (status, message) => {
    const { fixture, element, http } = await filled();

    await submit(fixture);
    expectPost(http, '/api/auth/login').flush(null, { status, statusText: 'x' });
    await fixture.whenStable();

    expect(element.querySelector('[role="alert"]')?.textContent).toContain(message);
    expect(element.querySelector<HTMLInputElement>('#password')!.value).toBe('');
  });

  it('weist bei jeder Ablehnung allgemein auf die Bestätigung hin und kann sie erneut senden', async () => {
    const { fixture, element, http } = await filled();
    expect(element.querySelector('[data-test="resend"]')).toBeNull();
    await submit(fixture);
    expectPost(http, '/api/auth/login').flush({ code: 'credentials.invalid' }, { status: 401, statusText: 'x' });
    await fixture.whenStable();

    const alert = element.querySelector('[role="alert"]')!.textContent;
    expect(alert).toContain('E-Mail oder Passwort ist falsch');
    expect(alert).toContain('noch nicht bestätigt');

    element.querySelector<HTMLButtonElement>('[data-test="resend"]')!.click();
    const resend = expectPost(http, '/api/auth/resend-confirmation');
    expect(resend.request.body).toEqual({ email: 'a@example.test' });
    resend.flush(null, { status: 202, statusText: 'Accepted' });
    await fixture.whenStable();

    expect(element.textContent).toContain('erneut gesendet');
  });

  // Bei anderen Fehlern wäre der Hinweis irreführend.
  it('bietet bei zu vielen Anfragen kein erneutes Senden an', async () => {
    const { fixture, element, http } = await filled();
    await submit(fixture);
    expectPost(http, '/api/auth/login').flush(null, { status: 429, statusText: 'x' });
    await fixture.whenStable();

    expect(element.querySelector('[data-test="resend"]')).toBeNull();
  });
});
