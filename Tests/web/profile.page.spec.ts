import { HttpTestingController } from '@angular/common/http/testing';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { Router } from '@angular/router';
import { SessionService } from '../../src/web/src/app/core/session.service';
import { ProfilePage } from '../../src/web/src/app/features/profile/profile.page';
import { QrCodeComponent } from '../../src/web/src/app/features/profile/qr-code.component';
import { expectPost, render, setup, submit, type } from './testing';

const me = { email: 'a@example.test', displayName: 'Alt', language: 'de', theme: 'system', roles: ['User', 'Administrator'] };

describe('Profilseite', () => {
  beforeEach(() => {
    setup();
    // jsdom kennt showModal nicht.
    HTMLDialogElement.prototype.showModal ??= function (this: HTMLDialogElement) { this.open = true; };
    HTMLDialogElement.prototype.close ??= function (this: HTMLDialogElement) { this.open = false; };
  });
  afterEach(() => {
    document.body.replaceChildren();
    vi.restoreAllMocks();
  });

  async function page(twoFactor = { enabled: false, recoveryCodesLeft: 0 }) {
    TestBed.inject(SessionService).load().subscribe();
    TestBed.inject(HttpTestingController).expectOne('/api/auth/me').flush(me);
    const rendered = await render(ProfilePage);
    rendered.http.expectOne('/api/auth/passkeys').flush([]);
    rendered.http.expectOne('/api/auth/two-factor').flush(twoFactor);
    await rendered.fixture.whenStable();
    return rendered;
  }

  const click = async (fixture: ComponentFixture<unknown>, test: string) => {
    (fixture.nativeElement as HTMLElement).querySelector<HTMLButtonElement>(`[data-test="${test}"]`)!.click();
    await fixture.whenStable();
  };

  const send = async (fixture: ComponentFixture<unknown>, form: string) => {
    (fixture.nativeElement as HTMLElement).querySelector(`[data-test="${form}"]`)!
      .dispatchEvent(new Event('submit', { cancelable: true }));
    await fixture.whenStable();
  };

  it('zeigt die E-Mail-Adresse und gliedert in Abschnitte', async () => {
    const { element } = await page();

    expect(element.querySelectorAll('h1').length).toBe(1);
    expect(element.querySelectorAll('h2').length).toBe(5);
    expect(element.textContent).toContain('a@example.test');
    expect([...element.querySelectorAll('[data-test="roles"] .badge')].map((badge) => badge.textContent!.trim()))
      .toEqual(['Benutzer', 'Administrator']);
    expect(element.querySelector<HTMLInputElement>('#displayName')!.value).toBe('Alt');
  });

  // Reiner Schmuck: Name und Adresse stehen als Text daneben.
  it.each([
    ['Anna Beispiel', 'anna@example.test', 'AB'],
    ['  jürgen   von der  weide ', 'j@example.test', 'JW'],
    ['Zoë', 'z@example.test', 'Z'],
    [null, 'maria@example.test', 'M'],
  ])('zeigt Initialen zu %s im Profilkopf', async (displayName, email, initials) => {
    TestBed.inject(SessionService).load().subscribe();
    TestBed.inject(HttpTestingController).expectOne('/api/auth/me').flush({ ...me, displayName, email });
    const { element } = await render(ProfilePage);

    const avatar = element.querySelector('.profile-hero .avatar')!;
    expect(avatar.textContent!.trim()).toBe(initials);
    expect(avatar.getAttribute('aria-hidden')).toBe('true');
  });

  it('speichert den Anzeigenamen und verwendet ihn in der Sitzung', async () => {
    const { fixture, element, http } = await page();

    await type(fixture, '#displayName', 'Maria');
    await send(fixture, 'name-form');
    const request = expectPost(http, '/api/profile/display-name');
    expect(request.request.method).toBe('PUT');
    expect(request.request.body).toEqual({ displayName: 'Maria' });
    request.flush(null, { status: 204, statusText: 'No Content' });
    await fixture.whenStable();

    expect(TestBed.inject(SessionService).session()?.displayName).toBe('Maria');
    expect(element.textContent).toContain('Gespeichert');
  });

  it('sendet einen zu langen Anzeigenamen nicht', async () => {
    const { fixture, element, http } = await page();

    await type(fixture, '#displayName', 'a'.repeat(51));
    await send(fixture, 'name-form');

    http.expectNone('/api/auth/antiforgery');
    expect(element.querySelector('#displayName')?.getAttribute('aria-invalid')).toBe('true');
  });

  it('ändert das Passwort und leert danach die Felder', async () => {
    const { fixture, element, http } = await page();
    expect(element.querySelector('#currentPassword')?.getAttribute('autocomplete')).toBe('current-password');
    expect(element.querySelector('#newPassword')?.getAttribute('autocomplete')).toBe('new-password');

    await type(fixture, '#currentPassword', 'ein-langes-passwort');
    await type(fixture, '#newPassword', 'ein-neues-langes-passwort');
    await send(fixture, 'password-form');
    const request = expectPost(http, '/api/auth/change-password');
    expect(request.request.body)
      .toEqual({ currentPassword: 'ein-langes-passwort', newPassword: 'ein-neues-langes-passwort' });
    request.flush(null, { status: 204, statusText: 'No Content' });
    await fixture.whenStable();

    expect(element.querySelector<HTMLInputElement>('#currentPassword')!.value).toBe('');
    expect(element.querySelector<HTMLInputElement>('#newPassword')!.value).toBe('');
    expect(element.textContent).toContain('Dein Passwort ist geändert');
  });

  it('richtet 2FA ein, zeigt die Codes einmal und verwirft sie', async () => {
    const { fixture, element, http } = await page();

    await click(fixture, 'setup');
    expectPost(http, '/api/auth/two-factor/setup')
      .flush({ sharedKey: 'ABCDEF', uri: 'otpauth://totp/App:a?secret=ABCDEF' });
    await fixture.whenStable();
    const qr = element.querySelector('svg[role="img"]')!;
    expect(qr.getAttribute('aria-label')).toBeTruthy();
    expect(element.textContent).toContain('ABCDEF');

    await type(fixture, '#setupCode', '123456');
    await send(fixture, 'enable-form');
    expectPost(http, '/api/auth/two-factor/enable').flush({ recoveryCodes: ['aaaa-1111', 'bbbb-2222'] });
    await fixture.whenStable();
    http.expectOne('/api/auth/two-factor').flush({ enabled: true, recoveryCodesLeft: 10 });
    await fixture.whenStable();

    expect(element.textContent).toContain('aaaa-1111');
    expect(element.textContent).not.toContain('ABCDEF');
    await click(fixture, 'codes-saved');
    expect(element.textContent).not.toContain('aaaa-1111');
  });

  it('deaktiviert 2FA erst nach Bestätigung', async () => {
    const { fixture, element, http } = await page({ enabled: true, recoveryCodesLeft: 10 });

    await click(fixture, 'disable');
    http.expectNone('/api/auth/antiforgery');
    expect(element.querySelector<HTMLDialogElement>('app-two-factor-section dialog')!.open).toBe(true);

    await click(fixture, 'confirm-disable');
    expectPost(http, '/api/auth/two-factor/disable').flush(null, { status: 204, statusText: 'No Content' });
    await fixture.whenStable();
    http.expectOne('/api/auth/two-factor').flush({ enabled: false, recoveryCodesLeft: 0 });
    await fixture.whenStable();

    expect(element.querySelector('[data-test="setup"]')).not.toBeNull();
  });

  it('erklärt beim Deaktivieren, dass Administratoren den letzten zweiten Faktor behalten', async () => {
    const { fixture, element, http } = await page({ enabled: true, recoveryCodesLeft: 10 });

    await click(fixture, 'disable');
    await click(fixture, 'confirm-disable');
    expectPost(http, '/api/auth/two-factor/disable')
      .flush({ code: 'admin.last_factor' }, { status: 409, statusText: 'Conflict' });
    await fixture.whenStable();

    expect(element.querySelector('app-two-factor-section [role="alert"]')?.textContent)
      .toContain('letzten zweiten Faktor');
  });

  it('verlangt bei alter Anmeldung eine erneute Anmeldung', async () => {
    const navigate = vi.spyOn(TestBed.inject(Router), 'navigate').mockResolvedValue(true);
    const { fixture, element, http } = await page();

    await click(fixture, 'setup');
    expectPost(http, '/api/auth/two-factor/setup')
      .flush({ code: 'auth.reauthentication_required' }, { status: 403, statusText: 'Forbidden' });
    await fixture.whenStable();
    expect(element.querySelector('[role="alert"]')?.textContent).toContain('Bitte melde dich erneut an');

    await click(fixture, 'reauthenticate');
    expectPost(http, '/api/auth/logout').flush(null, { status: 204, statusText: 'No Content' });
    await fixture.whenStable();

    expect(navigate).toHaveBeenCalledWith(['/login'], { queryParams: { returnUrl: '/profile' } });
  });
});

describe('QrCodeComponent', () => {
  beforeEach(setup);

  it('zeichnet ein quadratisches SVG mit Pfaddaten und Ruhezone', async () => {
    const fixture = TestBed.createComponent(QrCodeComponent);
    fixture.componentRef.setInput('value', 'otpauth://totp/App:a@example.test?secret=ABCDEF');
    fixture.componentRef.setInput('label', 'QR-Code');
    await fixture.whenStable();
    const svg = (fixture.nativeElement as HTMLElement).querySelector('svg')!;

    const [, , width, height] = svg.getAttribute('viewBox')!.split(' ').map(Number);
    expect(width).toBe(height);
    expect(width).toBeGreaterThanOrEqual(21 + 8);
    expect(svg.querySelector('path')!.getAttribute('d')!.startsWith('M')).toBe(true);
    expect(svg.querySelector('rect')!.getAttribute('fill')).toBe('#fff');
  });
});
