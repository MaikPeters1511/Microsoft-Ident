import { ComponentFixture, TestBed } from '@angular/core/testing';
import { ActivatedRoute, convertToParamMap } from '@angular/router';
import { SessionService } from '../../src/web/src/app/core/session.service';
import { UserDetailPage } from '../../src/web/src/app/features/admin/user-detail.page';
import { expectPost, render, setup } from './testing';

const details = {
  id: 'id-1', email: 'max@example.test', displayName: 'Max', confirmed: true, roles: ['User'],
  twoFactorEnabled: true, passkeyCount: 2, blockedAt: null, lockedOutUntil: null,
};

describe('Kontodetail', () => {
  beforeEach(() => {
    setup();
    TestBed.overrideProvider(ActivatedRoute, { useValue: { snapshot: { paramMap: convertToParamMap({ id: 'id-1' }) } } });
    HTMLDialogElement.prototype.showModal ??= function (this: HTMLDialogElement) { this.open = true; };
    HTMLDialogElement.prototype.close ??= function (this: HTMLDialogElement) { this.open = false; };
  });
  afterEach(() => {
    document.body.replaceChildren();
    vi.restoreAllMocks();
  });

  async function open(body: object = details, ownEmail = 'admin@example.test') {
    const rendered = await render(UserDetailPage);
    TestBed.inject(SessionService).load().subscribe();
    rendered.http.expectOne('/api/auth/me').flush({ email: ownEmail, language: 'de', theme: 'system' });
    rendered.http.expectOne('/api/admin/users/id-1').flush(body);
    await rendered.fixture.whenStable();
    return rendered;
  }

  const click = async (fixture: ComponentFixture<unknown>, name: string) => {
    (fixture.nativeElement as HTMLElement).querySelector<HTMLButtonElement>(`[data-test="${name}"]`)!.click();
    await fixture.whenStable();
  };
  const actions = (element: HTMLElement) =>
    [...element.querySelectorAll('[data-test="actions"] button')].map((b) => b.getAttribute('data-test'));

  it('zeigt Status, Rollen und die Anzahl der Passkeys', async () => {
    const { element } = await open();

    const text = element.querySelector('dl')!.textContent!;
    expect(text).toContain('Benutzer');
    expect(text).toContain('2');
    expect(actions(element)).toEqual(['grant', 'block', 'resetTwoFactor']);
  });

  it.each([
    [{ ...details, confirmed: false, twoFactorEnabled: false }, ['block', 'resend']],
    [{ ...details, blockedAt: '2026-11-25T10:00:00+00:00', roles: ['User', 'Administrator'] },
      ['revoke', 'unblock', 'resetTwoFactor']],
    [{ ...details, lockedOutUntil: '2026-11-25T10:15:00+00:00' }, ['grant', 'block', 'unblock', 'resetTwoFactor']],
  ])('bietet passende Aktionen an', async (body, expected) => {
    const { element } = await open(body);

    expect(actions(element)).toEqual(expected);
  });

  it('bietet beim eigenen Konto nichts an, was sich gegen einen selbst richtet', async () => {
    const { element } = await open({ ...details, roles: ['User', 'Administrator'] }, 'max@example.test');

    expect(actions(element)).toEqual([]);
  });

  it('befördert nur Konten mit zweitem Faktor und erklärt, warum', async () => {
    const { element } = await open({ ...details, twoFactorEnabled: false, passkeyCount: 0 });

    expect(actions(element)).toEqual(['block']);
    expect(element.textContent).toContain('wenn es einen Passkey oder 2FA hat');
  });

  it('setzt bei einem Administrator ohne Passkey keine 2FA zurück und erklärt, warum', async () => {
    const { element } = await open({ ...details, passkeyCount: 0, roles: ['User', 'Administrator'] });

    expect(actions(element)).toEqual(['revoke', 'block']);
    expect(element.textContent).toContain('zuerst die Administratorrolle entziehen');
  });

  it('zeigt ohne Anlass keinen Hinweis', async () => {
    const { element } = await open();

    expect(element.querySelectorAll('[data-test="hint"]').length).toBe(0);
  });

  it.each([
    ['admin.no_strong_factor', 'braucht zuerst einen Passkey oder 2FA'],
    ['admin.target_last_factor', 'Entziehe zuerst die Administratorrolle'],
  ])('erklärt den Konflikt %s', async (code, message) => {
    const { fixture, element, http } = await open({ ...details, blockedAt: '2026-11-25T10:00:00+00:00' });

    await click(fixture, 'unblock');
    expectPost(http, '/api/admin/users/id-1/unblock').flush({ code }, { status: 409, statusText: 'Conflict' });
    await fixture.whenStable();

    expect(element.querySelector('[role="alert"]')?.textContent).toContain(message);
  });

  it('hebt Aktionen, die jemandem Zugriff nehmen, als kritisch hervor', async () => {
    const { element } = await open({ ...details, roles: ['User', 'Administrator'] });

    const dangerous = [...element.querySelectorAll('[data-test="actions"] button.theme-danger')]
      .map((button) => button.getAttribute('data-test'));
    expect(dangerous).toEqual(['revoke', 'block', 'resetTwoFactor']);
  });

  it('sperrt erst nach Bestätigung und lädt danach neu', async () => {
    const { fixture, element, http } = await open();

    await click(fixture, 'block');
    http.expectNone('/api/auth/antiforgery');
    const dialog = element.querySelector('dialog')!;
    expect(dialog.open).toBe(true);
    expect(dialog.textContent).toContain('max@example.test');

    await click(fixture, 'confirm');
    const request = expectPost(http, '/api/admin/users/id-1/block');
    expect(request.request.method).toBe('POST');
    request.flush(null, { status: 204, statusText: 'No Content' });
    await fixture.whenStable();
    http.expectOne('/api/admin/users/id-1').flush({ ...details, blockedAt: '2026-11-25T10:00:00+00:00' });
    await fixture.whenStable();

    expect(element.querySelector('[role="status"]')?.textContent).toContain('ausgeführt');
    expect(actions(element)).toContain('unblock');
    // Der benutzte Knopf ist weg; ohne Ziel fiele der Fokus an den Seitenanfang (WCAG 2.4.3).
    expect(document.activeElement).toBe(element.querySelector('[role="status"]'));
  });

  it('entsperrt ohne Dialog', async () => {
    const { fixture, http } = await open({ ...details, blockedAt: '2026-11-25T10:00:00+00:00' });

    await click(fixture, 'unblock');

    expectPost(http, '/api/admin/users/id-1/unblock').flush(null, { status: 204, statusText: 'No Content' });
  });

  it.each([
    [{ code: 'auth.reauthentication_required' }, 403, 'app-reauthentication-notice'],
    [{ code: 'admin.self' }, 409, '[role="alert"]'],
  ])('erklärt eine abgelehnte Aktion', async (body, status, selector) => {
    const { fixture, element, http } = await open({ ...details, blockedAt: '2026-11-25T10:00:00+00:00' });

    await click(fixture, 'unblock');
    expectPost(http, '/api/admin/users/id-1/unblock').flush(body, { status, statusText: 'x' });
    await fixture.whenStable();

    expect(element.querySelector(selector)).not.toBeNull();
  });
});
