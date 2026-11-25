import { TestBed } from '@angular/core/testing';
import { ActivatedRoute, Router, convertToParamMap } from '@angular/router';
import { SessionService } from '../../src/web/src/app/core/session.service';
import { ResetPasswordPage } from '../../src/web/src/app/features/recovery/reset-password.page';
import { expectPost, render, setup, submit, type } from './testing';

describe('ResetPasswordPage', () => {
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

  async function send(password = 'ein-neues-langes-passwort') {
    const page = await render(ResetPasswordPage);
    await type(page.fixture, '#password', password);
    await submit(page.fixture);
    return page;
  }

  it('entfernt das Token aus der Adresszeile und nutzt new-password', async () => {
    const navigate = vi.spyOn(TestBed.inject(Router), 'navigate').mockResolvedValue(true);
    const { element } = await render(ResetPasswordPage);

    expect(navigate).toHaveBeenCalledWith([], expect.objectContaining({ replaceUrl: true, queryParams: {} }));
    expect(element.querySelector('#password')?.getAttribute('autocomplete')).toBe('new-password');
  });

  it('sendet ein zu kurzes Passwort nicht', async () => {
    const { element, http } = await send('kurz');
    http.expectNone('/api/auth/antiforgery');
    expect(element.querySelector('#password')?.getAttribute('aria-invalid')).toBe('true');
  });

  it('meldet Erfolg, verlinkt die Anmeldung, fokussiert die Überschrift und leert die Sitzung', async () => {
    const clear = vi.spyOn(TestBed.inject(SessionService), 'clear');
    const { fixture, element, http } = await send();
    expect(element.querySelector<HTMLButtonElement>('button[type="submit"]')!.disabled).toBe(true);

    const request = expectPost(http, '/api/auth/reset-password');
    expect(request.request.body).toEqual({ accountId: 'id-1', token: 'tok-1', password: 'ein-neues-langes-passwort' });
    request.flush(null, { status: 204, statusText: 'No Content' });
    await fixture.whenStable();

    expect(element.querySelector('[role="status"]')?.textContent).toContain('Dein Passwort ist geändert');
    expect(element.querySelector('a[href="/login"]')).not.toBeNull();
    expect(document.activeElement?.tagName).toBe('H1');
    expect(clear).toHaveBeenCalled();
  });

  it('verweist bei ungültigem Link auf eine neue Anforderung', async () => {
    const { fixture, element, http } = await send();
    expectPost(http, '/api/auth/reset-password')
      .flush({ errors: { errors: ['token.invalid'] } }, { status: 400, statusText: 'x' });
    await fixture.whenStable();

    expect(element.querySelector('[role="alert"]')?.textContent).toContain('Link ist ungültig oder abgelaufen');
    expect(element.querySelector('a[href="/forgot-password"]')).not.toBeNull();
    expect(element.querySelector('form')).toBeNull();
  });

  it('behält bei unzulässigem Passwort das Formular', async () => {
    const { fixture, element, http } = await send();
    expectPost(http, '/api/auth/reset-password')
      .flush({ errors: { errors: ['password.invalid'] } }, { status: 400, statusText: 'x' });
    await fixture.whenStable();

    expect(element.querySelector('[role="alert"]')?.textContent).toContain('nicht zulässig');
    expect(element.querySelector('form')).not.toBeNull();
  });
});
