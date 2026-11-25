import { TestBed } from '@angular/core/testing';
import { ActivatedRoute, Router, convertToParamMap } from '@angular/router';
import { ConfirmEmailPage } from '../../src/web/src/app/features/registration/confirm-email.page';
import { expectPost, render, setup, submit, type } from './testing';

describe('ConfirmEmailPage', () => {
  beforeEach(() => {
    setup();
    TestBed.overrideProvider(ActivatedRoute, {
      useValue: { snapshot: { queryParamMap: convertToParamMap({ accountId: 'id-1', token: 'tok-1' }) } },
    });
  });
  afterEach(() => {
    document.body.replaceChildren();
    vi.restoreAllMocks();
  });

  async function send(password = 'ein-langes-passwort') {
    const page = await render(ConfirmEmailPage);
    await type(page.fixture, '#password', password);
    await submit(page.fixture);
    return page;
  }

  it('bestätigt nicht schon beim Öffnen, sondern fragt nach dem Passwort', async () => {
    const { element, http } = await render(ConfirmEmailPage);

    http.expectNone('/api/auth/antiforgery');
    expect(element.querySelector('#password')?.getAttribute('autocomplete')).toBe('current-password');
  });

  it('entfernt das Token aus der Adresszeile', async () => {
    const navigate = vi.spyOn(TestBed.inject(Router), 'navigate').mockResolvedValue(true);

    await render(ConfirmEmailPage);

    expect(navigate).toHaveBeenCalledWith([], expect.objectContaining({ replaceUrl: true, queryParams: {} }));
  });

  it('sendet ohne Passwort nichts', async () => {
    const { element, http } = await send('');

    http.expectNone('/api/auth/antiforgery');
    expect(element.querySelector('#password')?.getAttribute('aria-invalid')).toBe('true');
  });

  it('sendet Link und Passwort, meldet Erfolg und verlinkt die Anmeldung', async () => {
    const { fixture, element, http } = await send();

    const request = expectPost(http, '/api/auth/confirm-email');
    expect(request.request.body).toEqual({ accountId: 'id-1', token: 'tok-1', password: 'ein-langes-passwort' });
    request.flush(null, { status: 204, statusText: 'No Content' });
    await fixture.whenStable();

    expect(element.querySelector('[role="status"]')?.textContent).toContain('Dein Konto ist bestätigt');
    expect(element.querySelector('a[href="/login"]')).not.toBeNull();
    expect(document.activeElement?.tagName).toBe('H1');
  });

  it('lässt bei falschem Passwort einen neuen Versuch zu und verweist auf die Wiederherstellung', async () => {
    const { fixture, element, http } = await send('falsches-passwort');
    expectPost(http, '/api/auth/confirm-email')
      .flush({ errors: { errors: ['password.wrong'] } }, { status: 400, statusText: 'x' });
    await fixture.whenStable();

    expect(element.querySelector('[role="alert"]')?.textContent)
      .toContain('Das Passwort ist falsch, oder das Konto ist vorübergehend gesperrt.');
    expect(element.querySelector('a[href="/forgot-password"]')).not.toBeNull();
    expect(element.querySelector<HTMLInputElement>('#password')!.value).toBe('');
  });

  it('bietet bei ungültigem Link eine neue Nachricht an', async () => {
    const { fixture, element, http } = await send();
    expectPost(http, '/api/auth/confirm-email')
      .flush({ errors: { errors: ['token.invalid'] } }, { status: 400, statusText: 'x' });
    await fixture.whenStable();
    expect(element.querySelector('[role="alert"]')?.textContent).toContain('Link ist ungültig oder abgelaufen');
    expect(element.querySelector('#password')).toBeNull();

    await type(fixture, '#email', 'maria@example.test');
    await submit(fixture);
    expectPost(http, '/api/auth/resend-confirmation').flush(null, { status: 202, statusText: 'Accepted' });
    await fixture.whenStable();

    expect(element.textContent).toContain('erneut gesendet');
  });
});
