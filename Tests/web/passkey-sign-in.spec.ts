import { HttpTestingController } from '@angular/common/http/testing';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { ActivatedRoute, Router, convertToParamMap } from '@angular/router';
import { WEB_AUTHN } from '../../src/web/src/app/core/web-authn';
import { LoginPage } from '../../src/web/src/app/features/session/login.page';
import { FakeWebAuthn, settle } from './fake-webauthn';
import { expectPost, render, setup, submit, type } from './testing';

describe('Anmeldung mit Passkey', () => {
  let webAuthn: FakeWebAuthn;

  beforeEach(() => {
    webAuthn = new FakeWebAuthn();
    setup();
    TestBed.overrideProvider(ActivatedRoute, { useValue: { snapshot: { queryParamMap: convertToParamMap({}) } } });
    TestBed.overrideProvider(WEB_AUTHN, { useValue: webAuthn });
  });
  afterEach(() => {
    document.body.replaceChildren();
    vi.restoreAllMocks();
  });

  const button = (element: HTMLElement) => element.querySelector<HTMLButtonElement>('[data-test="passkey"]');

  async function advance(fixture: ComponentFixture<unknown>) {
    await settle();
    await fixture.whenStable();
  }

  async function answerOptions(fixture: ComponentFixture<unknown>, http: HttpTestingController) {
    expectPost(http, '/api/auth/passkeys/request-options').flush({ challenge: 'abc' });
    await advance(fixture);
  }

  it('Gerät ohne Passkey-Unterstützung: keine Passkey-Aktion, Passwort funktioniert', async () => {
    webAuthn.isSupported = false;
    const { fixture, element, http } = await render(LoginPage);
    await advance(fixture);

    expect(button(element)).toBeNull();
    expect(element.querySelector('.or-divider')).toBeNull();
    http.expectNone('/api/auth/antiforgery');

    await type(fixture, '#email', 'a@example.test');
    await type(fixture, '#password', 'ein-langes-passwort');
    await submit(fixture);
    expectPost(http, '/api/auth/login').flush(null, { status: 401, statusText: 'x' });
  });

  it('bietet den Button an und kennzeichnet das E-Mail-Feld für Conditional UI', async () => {
    const { fixture, element } = await render(LoginPage);
    await advance(fixture);

    expect(button(element)?.textContent?.trim()).toBe('Mit Passkey anmelden');
    // Trennt die beiden Wege sichtbar voneinander.
    expect(element.querySelector('app-passkey-sign-in .or-divider')?.textContent?.trim()).toBe('oder');
    expect(element.querySelector('#email')?.getAttribute('autocomplete')).toBe('username webauthn');
  });

  it('meldet mit Passkey an', async () => {
    const navigate = vi.spyOn(TestBed.inject(Router), 'navigateByUrl').mockResolvedValue(true);
    const { fixture, element, http } = await render(LoginPage);
    await advance(fixture);

    button(element)!.click();
    await answerOptions(fixture, http);
    webAuthn.gets[0].resolve('{"id":"x"}');
    await advance(fixture);
    const request = expectPost(http, '/api/auth/passkeys/sign-in');
    expect(request.request.body).toEqual({ credentialJson: '{"id":"x"}' });
    request.flush(null, { status: 204, statusText: 'No Content' });
    await advance(fixture);
    http.expectOne('/api/auth/me').flush({ email: 'a@example.test', displayName: null, language: 'de', theme: 'system' });
    await advance(fixture);

    expect(navigate).toHaveBeenCalledWith('/profile');
  });

  it.each([
    ['NotAllowedError', 'Die Anmeldung mit Passkey wurde abgebrochen'],
    ['SecurityError', 'Etwas ist schiefgelaufen'],
  ])('meldet %s verständlich', async (name, message) => {
    const { fixture, element, http } = await render(LoginPage);
    await advance(fixture);

    button(element)!.click();
    await answerOptions(fixture, http);
    webAuthn.gets[0].reject(new DOMException('x', name));
    await advance(fixture);

    expect(element.textContent).toContain(message);
    expect(button(element)!.disabled).toBe(false);
  });

  it('meldet einen abgelehnten Passkey', async () => {
    const { fixture, element, http } = await render(LoginPage);
    await advance(fixture);

    button(element)!.click();
    await answerOptions(fixture, http);
    webAuthn.gets[0].resolve('{}');
    await advance(fixture);
    expectPost(http, '/api/auth/passkeys/sign-in').flush(null, { status: 401, statusText: 'x' });
    await advance(fixture);

    expect(element.querySelector('[role="alert"]')?.textContent).toContain('Dieser Passkey wurde nicht angenommen');
  });

  it('startet Conditional UI nur, wenn der Browser sie anbietet', async () => {
    const { fixture, http } = await render(LoginPage);
    await advance(fixture);
    http.expectNone('/api/auth/antiforgery');
  });

  async function withConditional() {
    webAuthn.conditional = true;
    const page = await render(LoginPage);
    await advance(page.fixture);
    return page;
  }

  it('bricht die laufende Anfrage ab, bevor das Passwort gesendet wird', async () => {
    const { fixture, http } = await withConditional();
    await answerOptions(fixture, http);
    expect(webAuthn.gets[0].mediation).toBe('conditional');

    await type(fixture, '#email', 'a@example.test');
    await type(fixture, '#password', 'ein-langes-passwort');
    await submit(fixture);
    await advance(fixture);

    expect(webAuthn.gets[0].signal!.aborted).toBe(true);
    expectPost(http, '/api/auth/login').flush({ twoFactorRequired: true });
  });

  // Sonst könnte die verspätete Antwort das Cookie des offenen zweiten Faktors überschreiben.
  it('wartet mit dem Passwort, bis ein laufender Optionsabruf beendet ist', async () => {
    const { fixture, http } = await withConditional();
    const token = http.expectOne('/api/auth/antiforgery');
    token.flush(null);
    const options = http.expectOne('/api/auth/passkeys/request-options');

    await type(fixture, '#email', 'a@example.test');
    await type(fixture, '#password', 'ein-langes-passwort');
    await submit(fixture);
    await advance(fixture);
    http.expectNone('/api/auth/antiforgery');

    options.flush({ challenge: 'abc' });
    await advance(fixture);
    expectPost(http, '/api/auth/login').flush({ twoFactorRequired: true });
  });

  it('bricht beim Verlassen der Seite ab', async () => {
    const { fixture, http } = await withConditional();
    await answerOptions(fixture, http);

    fixture.destroy();

    expect(webAuthn.gets[0].signal!.aborted).toBe(true);
  });
});
