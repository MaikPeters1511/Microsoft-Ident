import { Type } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { ActivatedRoute, convertToParamMap } from '@angular/router';
import { DisplayNameSection } from '../../src/web/src/app/features/profile/display-name.section';
import { PasskeysSection } from '../../src/web/src/app/features/profile/passkeys.section';
import { PasswordSection } from '../../src/web/src/app/features/profile/password.section';
import { TwoFactorSection } from '../../src/web/src/app/features/profile/two-factor.section';
import { ForgotPasswordPage } from '../../src/web/src/app/features/recovery/forgot-password.page';
import { ResetPasswordPage } from '../../src/web/src/app/features/recovery/reset-password.page';
import { ConfirmEmailPage } from '../../src/web/src/app/features/registration/confirm-email.page';
import { RegisterPage } from '../../src/web/src/app/features/registration/register.page';
import { LoginPage } from '../../src/web/src/app/features/session/login.page';
import { SecondFactorComponent } from '../../src/web/src/app/features/session/second-factor.component';
import { expectPost, render, setup, submit, type } from './testing';

/** Der Fokus liegt auf einem fehlerhaften Feld, und dessen Beschreibung ist die Fehlermeldung. */
function expectFocusedError(element: HTMLElement) {
  const field = document.activeElement as HTMLElement;
  expect(field.getAttribute('aria-invalid')).toBe('true');
  const description = element.querySelector(`#${field.getAttribute('aria-describedby')}`);
  expect(description?.textContent?.trim()).toBeTruthy();
}

describe('Fehler werden dem Feld zugeordnet und angekündigt', () => {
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

  it.each<[string, Type<unknown>]>([
    ['Registrierung', RegisterPage],
    ['Anmeldung', LoginPage],
    ['Passwort vergessen', ForgotPasswordPage],
    ['Passwort zurücksetzen', ResetPasswordPage],
    ['Bestätigung', ConfirmEmailPage],
    ['zweiter Faktor', SecondFactorComponent],
    ['Passwort ändern', PasswordSection],
  ])('%s: leeres Absenden', async (_name, component) => {
    const { fixture, element } = await render(component);
    (document.activeElement as HTMLElement | null)?.blur();

    await submit(fixture);
    await fixture.whenStable();

    expectFocusedError(element);
  });

  it('Anzeigename: zu lang', async () => {
    const { fixture, element } = await render(DisplayNameSection);

    await type(fixture, '#displayName', 'a'.repeat(51));
    await submit(fixture);

    expectFocusedError(element);
  });

  const settle = async (fixture: ComponentFixture<unknown>) => {
    await new Promise((resolve) => setTimeout(resolve));
    await fixture.whenStable();
  };

  it('2FA einrichten: leerer Code', async () => {
    const { fixture, element, http } = await render(TwoFactorSection);
    http.expectOne('/api/auth/two-factor').flush({ enabled: false, recoveryCodesLeft: 0 });
    await settle(fixture);
    element.querySelector<HTMLButtonElement>('[data-test="setup"]')!.click();
    await settle(fixture);
    expectPost(http, '/api/auth/two-factor/setup').flush({ sharedKey: 'ABC', uri: 'otpauth://totp/App:a?secret=ABC' });
    await settle(fixture);

    element.querySelector('[data-test="enable-form"]')!.dispatchEvent(new Event('submit', { cancelable: true }));
    await settle(fixture);

    expectFocusedError(element);
    http.expectNone('/api/auth/antiforgery');
  });

  it('Passkey umbenennen: leerer Name', async () => {
    const { fixture, element, http } = await render(PasskeysSection);
    http.expectOne('/api/auth/passkeys').flush([{ id: 'id-1', name: 'Laptop', createdAt: '2026-11-25T10:00:00+00:00' }]);
    await settle(fixture);
    element.querySelector<HTMLButtonElement>('[aria-label="Laptop umbenennen"]')!.click();
    await settle(fixture);

    await type(fixture, '#passkeyName', '   ');
    await submit(fixture);

    expectFocusedError(element);
  });
});
