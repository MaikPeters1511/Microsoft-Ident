import { TestBed } from '@angular/core/testing';
import { ActivatedRoute, Router, convertToParamMap } from '@angular/router';
import { SessionService } from '../../src/web/src/app/core/session.service';
import { AccountSection } from '../../src/web/src/app/features/profile/account.section';
import { CancelDeletionPage } from '../../src/web/src/app/features/session/cancel-deletion.page';
import { LoginPage } from '../../src/web/src/app/features/session/login.page';
import { settle } from './fake-webauthn';
import { expectPost, render, setup, submit, type } from './testing';

describe('Konto löschen und Datenexport', () => {
  beforeEach(() => {
    setup();
    HTMLDialogElement.prototype.showModal ??= function (this: HTMLDialogElement) { this.open = true; };
    HTMLDialogElement.prototype.close ??= function (this: HTMLDialogElement) { this.open = false; };
  });
  afterEach(() => {
    document.body.replaceChildren();
    vi.restoreAllMocks();
  });

  const click = (element: HTMLElement, name: string) =>
    element.querySelector<HTMLButtonElement>(`[data-test="${name}"]`)!.click();

  it('Rückfrage zum Löschen abbrechen', async () => {
    const { fixture, element, http } = await render(AccountSection);

    click(element, 'delete');
    await fixture.whenStable();
    expect(element.querySelector('dialog')!.open).toBe(true);
    click(element, 'cancel');
    await fixture.whenStable();

    expect(element.querySelector('dialog')!.open).toBe(false);
    http.expectNone('/api/auth/antiforgery');
  });

  it('beantragt nach der Bestätigung die Löschung und führt zur Anmeldung', async () => {
    const { fixture, element, http } = await render(AccountSection);
    const navigate = vi.spyOn(TestBed.inject(Router), 'navigate').mockResolvedValue(true);
    const clear = vi.spyOn(TestBed.inject(SessionService), 'clear');

    click(element, 'delete');
    click(element, 'confirm');
    await settle();
    expectPost(http, '/api/account/deletion').flush(null, { status: 204, statusText: 'No Content' });
    await fixture.whenStable();

    expect(clear).toHaveBeenCalled();
    expect(navigate).toHaveBeenCalledWith(['/login'], { queryParams: { deletion: 'requested' } });
  });

  it('verlangt bei veralteter Anmeldung eine neue und beantragt nichts', async () => {
    const { fixture, element, http } = await render(AccountSection);
    const clear = vi.spyOn(TestBed.inject(SessionService), 'clear');

    click(element, 'delete');
    click(element, 'confirm');
    await settle();
    expectPost(http, '/api/account/deletion')
      .flush({ code: 'auth.reauthentication_required' }, { status: 403, statusText: 'x' });
    await fixture.whenStable();

    expect(clear).not.toHaveBeenCalled();
    expect(element.querySelector('[data-test="reauthenticate"]')).not.toBeNull();
  });

  it('nennt den letzten Administrator als Grund', async () => {
    const { fixture, element, http } = await render(AccountSection);

    click(element, 'delete');
    click(element, 'confirm');
    await settle();
    expectPost(http, '/api/account/deletion')
      .flush({ code: 'deletion.last_administrator' }, { status: 409, statusText: 'x' });
    await fixture.whenStable();

    expect(element.querySelector('[role="alert"]')!.textContent).toContain('letzte Administrator');
  });

  it('verlangt bei einem Konto mit Passkey oder 2FA eine starke Anmeldung', async () => {
    const { fixture, element, http } = await render(AccountSection);

    click(element, 'delete');
    click(element, 'confirm');
    await settle();
    expectPost(http, '/api/account/deletion')
      .flush({ code: 'auth.strong_sign_in_required' }, { status: 403, statusText: 'x' });
    await fixture.whenStable();

    expect(element.querySelector('[role="alert"]')!.textContent).toContain('Passkey');
  });

  it('lädt die eigenen Daten als Datei herunter', async () => {
    const { fixture, element, http } = await render(AccountSection);
    const create = vi.fn().mockReturnValue('blob:export');
    const revoke = vi.fn();
    Object.assign(URL, { createObjectURL: create, revokeObjectURL: revoke });
    const anchor = vi.spyOn(HTMLAnchorElement.prototype, 'click').mockImplementation(() => undefined);

    click(element, 'export');
    await fixture.whenStable();
    http.expectOne('/api/account/export').flush({ account: { email: 'a@example.test' } });
    await fixture.whenStable();

    expect(create).toHaveBeenCalledOnce();
    expect(anchor).toHaveBeenCalledOnce();
    expect(revoke).toHaveBeenCalledWith('blob:export');
  });

  it('meldet einen gescheiterten Export und lädt nichts herunter', async () => {
    const { fixture, element, http } = await render(AccountSection);
    const create = vi.fn();
    Object.assign(URL, { createObjectURL: create, revokeObjectURL: vi.fn() });

    click(element, 'export');
    await fixture.whenStable();
    http.expectOne('/api/account/export').flush(null, { status: 500, statusText: 'x' });
    await fixture.whenStable();

    expect(create).not.toHaveBeenCalled();
    expect(element.querySelector('[role="alert"]')).not.toBeNull();
  });

  it('sagt auf der Anmeldeseite, dass die Löschung vorgemerkt ist', async () => {
    TestBed.overrideProvider(ActivatedRoute, {
      useValue: { snapshot: { queryParamMap: convertToParamMap({ deletion: 'requested' }) } },
    });
    const { element } = await render(LoginPage);

    const notice = element.querySelector('[data-test="deletion-requested"]')!;
    expect(notice.getAttribute('role')).toBe('status');
    expect(notice.textContent).toContain('14 Tage');
  });

  describe('Widerruf', () => {
    const open = (query: Record<string, string>) =>
      TestBed.overrideProvider(ActivatedRoute, { useValue: { snapshot: { queryParamMap: convertToParamMap(query) } } });

    it('sendet Konto, Token und Passwort, nie den Link allein', async () => {
      open({ accountId: 'konto-1', token: 'tok-1' });
      const { fixture, element, http } = await render(CancelDeletionPage);
      vi.spyOn(TestBed.inject(Router), 'navigate').mockResolvedValue(true);

      http.expectNone('/api/account/deletion/cancel'); // das Öffnen des Links widerruft nichts
      await type(fixture, '#password', 'ein-langes-passwort');
      await submit(fixture);
      const request = expectPost(http, '/api/account/deletion/cancel');
      expect(request.request.body).toEqual({ accountId: 'konto-1', token: 'tok-1', password: 'ein-langes-passwort' });
      request.flush(null, { status: 204, statusText: 'No Content' });
      await fixture.whenStable();

      expect(element.querySelector('[role="status"]')!.textContent).toContain('widerrufen');
    });

    it('verlangt ein Passwort', async () => {
      open({ accountId: 'konto-1', token: 'tok-1' });
      const { fixture, http } = await render(CancelDeletionPage);
      vi.spyOn(TestBed.inject(Router), 'navigate').mockResolvedValue(true);

      await submit(fixture);

      http.expectNone('/api/auth/antiforgery');
    });

    it.each([
      ['token.invalid', 'ungültig'],
      ['password.wrong', 'falsch'],
    ])('zeigt bei %s nur eine allgemeine Meldung', async (code, text) => {
      open({ accountId: 'konto-1', token: 'tok-1' });
      const { fixture, element, http } = await render(CancelDeletionPage);
      vi.spyOn(TestBed.inject(Router), 'navigate').mockResolvedValue(true);

      await type(fixture, '#password', 'ein-langes-passwort');
      await submit(fixture);
      expectPost(http, '/api/account/deletion/cancel')
        .flush({ errors: { errors: [code] } }, { status: 400, statusText: 'x' });
      await fixture.whenStable();

      expect(element.querySelector('[role="alert"]')!.textContent).toContain(text);
      expect(element.querySelector('[role="alert"]')!.textContent).not.toContain('konto-1');
    });
  });
});
