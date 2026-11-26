import { HttpTestingController } from '@angular/common/http/testing';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { PreferencesService } from '../../src/web/src/app/core/preferences.service';
import { WEB_AUTHN } from '../../src/web/src/app/core/web-authn';
import { PasskeysSection } from '../../src/web/src/app/features/profile/passkeys.section';
import { FakeWebAuthn, settle } from './fake-webauthn';
import { expectPost, render, setup, submit, type } from './testing';

const items = [
  { id: 'id-1', name: 'Laptop', createdAt: '2026-11-25T10:00:00+00:00' },
  { id: 'id-2', name: 'Handy', createdAt: '2026-11-24T10:00:00+00:00' },
];

describe('Passkeys im Profil', () => {
  let webAuthn: FakeWebAuthn;

  beforeEach(() => {
    webAuthn = new FakeWebAuthn();
    setup();
    TestBed.overrideProvider(WEB_AUTHN, { useValue: webAuthn });
    HTMLDialogElement.prototype.showModal ??= function (this: HTMLDialogElement) { this.open = true; };
    HTMLDialogElement.prototype.close ??= function (this: HTMLDialogElement) { this.open = false; };
  });
  afterEach(() => {
    document.body.replaceChildren();
    vi.restoreAllMocks();
  });

  async function advance(fixture: ComponentFixture<unknown>) {
    await settle();
    await fixture.whenStable();
  }

  async function page(list = items) {
    const rendered = await render(PasskeysSection);
    rendered.http.expectOne('/api/auth/passkeys').flush(list);
    await rendered.fixture.whenStable();
    return rendered;
  }

  const click = async (fixture: ComponentFixture<unknown>, selector: string) => {
    (fixture.nativeElement as HTMLElement).querySelector<HTMLButtonElement>(selector)!.click();
    await advance(fixture);
  };

  async function startAdding(fixture: ComponentFixture<unknown>, http: HttpTestingController) {
    await click(fixture, '[data-test="add"]');
    expectPost(http, '/api/auth/passkeys/creation-options').flush({ challenge: 'abc' });
    await advance(fixture);
  }

  it('zeigt Namen und Datum in der aktiven Sprache, jede Aktion eindeutig benannt', async () => {
    const { fixture, element } = await page();

    expect(element.textContent).toContain('Laptop');
    expect(element.textContent).toContain('25.11.2026');
    const names = [...element.querySelectorAll('li button')].map((b) => b.getAttribute('aria-label'));
    expect(names).toContain('Laptop umbenennen');
    expect(names).toContain('Handy löschen');
    expect(new Set(names).size).toBe(names.length);

    TestBed.inject(PreferencesService).setLanguage('en');
    await fixture.whenStable();
    expect(element.textContent).toContain('11/25/2026');
  });

  it('erlaubt ohne Browser-Unterstützung das Verwalten, aber kein Hinzufügen', async () => {
    webAuthn.isSupported = false;
    const { element } = await page();

    expect(element.querySelector('[data-test="add"]')).toBeNull();
    expect(element.querySelectorAll('li').length).toBe(2);
  });

  it('fügt hinzu und lädt die Liste neu', async () => {
    const { fixture, element, http } = await page([]);

    await startAdding(fixture, http);
    webAuthn.creates[0].resolve('{"id":"neu"}');
    await advance(fixture);
    const request = expectPost(http, '/api/auth/passkeys/register');
    expect(request.request.body).toEqual({ credentialJson: '{"id":"neu"}' });
    request.flush(null, { status: 204, statusText: 'No Content' });
    await advance(fixture);
    http.expectOne('/api/auth/passkeys').flush(items);
    await advance(fixture);

    expect(element.querySelectorAll('li').length).toBe(2);
  });

  it.each([
    ['InvalidStateError', 'gibt es bereits einen Passkey'],
    ['NotAllowedError', 'abgebrochen'],
  ])('meldet %s und erlaubt einen neuen Versuch', async (name, message) => {
    const { fixture, element, http } = await page([]);

    await startAdding(fixture, http);
    webAuthn.creates[0].reject(new DOMException('x', name));
    await advance(fixture);

    expect(element.querySelector('[role="alert"]')?.textContent).toContain(message);
    expect(element.querySelector<HTMLButtonElement>('[data-test="add"]')!.disabled).toBe(false);
  });

  it('meldet die Höchstzahl', async () => {
    const { fixture, element, http } = await page();

    await click(fixture, '[data-test="add"]');
    expectPost(http, '/api/auth/passkeys/creation-options')
      .flush({ code: 'passkey.limit' }, { status: 409, statusText: 'Conflict' });
    await advance(fixture);

    expect(element.querySelector('[role="alert"]')?.textContent).toContain('Höchstzahl von 10');
  });

  it('erklärt, dass Administratoren den letzten zweiten Faktor behalten', async () => {
    const { fixture, element, http } = await page();

    await click(fixture, '[aria-label="Handy löschen"]');
    await click(fixture, '[data-test="confirm-delete"]');
    expectPost(http, '/api/auth/passkeys/id-2')
      .flush({ code: 'admin.last_factor' }, { status: 409, statusText: 'Conflict' });
    await advance(fixture);

    const alert = element.querySelector('[role="alert"]')?.textContent;
    expect(alert).toContain('letzten zweiten Faktor');
    expect(alert).not.toContain('Höchstzahl');
  });

  it('benennt um und sendet ungültige Namen nicht', async () => {
    const { fixture, element, http } = await page();
    await click(fixture, '[aria-label="Laptop umbenennen"]');

    for (const invalid of ['   ', 'a'.repeat(51)]) {
      await type(fixture, '#passkeyName', invalid);
      await submit(fixture);
      http.expectNone('/api/auth/antiforgery');
      expect(element.querySelector('#passkeyName')?.getAttribute('aria-invalid')).toBe('true');
    }

    await type(fixture, '#passkeyName', 'Arbeitsrechner');
    await submit(fixture);
    const request = expectPost(http, '/api/auth/passkeys/id-1');
    expect(request.request.method).toBe('PUT');
    expect(request.request.body).toEqual({ name: 'Arbeitsrechner' });
    request.flush(null, { status: 204, statusText: 'No Content' });
    await advance(fixture);
    http.expectOne('/api/auth/passkeys').flush(items);
  });

  it('löscht erst nach Bestätigung und nennt die bleibende Passwort-Anmeldung', async () => {
    const { fixture, element, http } = await page();

    await click(fixture, '[aria-label="Handy löschen"]');
    http.expectNone('/api/auth/antiforgery');
    const dialog = element.querySelector('dialog')!;
    expect(dialog.open).toBe(true);
    expect(dialog.textContent).toContain('Handy');
    expect(dialog.textContent).toContain('Passwort');

    await click(fixture, '[data-test="confirm-delete"]');
    const request = expectPost(http, '/api/auth/passkeys/id-2');
    expect(request.request.method).toBe('DELETE');
    request.flush(null, { status: 204, statusText: 'No Content' });
    await advance(fixture);
    http.expectOne('/api/auth/passkeys').flush([items[0]]);
  });

  it('erklärt Administratoren, dass dafür eine starke Anmeldung nötig ist', async () => {
    const { fixture, element, http } = await page();

    await click(fixture, '[data-test="add"]');
    expectPost(http, '/api/auth/passkeys/creation-options')
      .flush({ code: 'admin.strong_authentication_required' }, { status: 403, statusText: 'Forbidden' });
    await advance(fixture);

    expect(element.querySelector('[role="alert"]')?.textContent).toContain('Passkey oder mit 2FA');
  });

  it('verlangt bei alter Anmeldung eine erneute Anmeldung', async () => {
    const { fixture, element, http } = await page();

    await click(fixture, '[data-test="add"]');
    expectPost(http, '/api/auth/passkeys/creation-options')
      .flush({ code: 'auth.reauthentication_required' }, { status: 403, statusText: 'Forbidden' });
    await advance(fixture);

    expect(element.querySelector('app-reauthentication-notice')?.textContent).toContain('Bitte melde dich erneut an');
  });
});
