import { TestBed } from '@angular/core/testing';
import { ActivatedRoute, Router, convertToParamMap } from '@angular/router';
import { SessionService } from '../../src/web/src/app/core/session.service';
import { SignOutEverywhereSection } from '../../src/web/src/app/features/profile/sign-out-everywhere.section';
import { LoginPage } from '../../src/web/src/app/features/session/login.page';
import { settle } from './fake-webauthn';
import { expectPost, render, setup } from './testing';

describe('Überall abmelden', () => {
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

  it('Rückfrage abbrechen', async () => {
    const { fixture, element, http } = await render(SignOutEverywhereSection);

    click(element, 'sign-out-everywhere');
    await fixture.whenStable();
    expect(element.querySelector('dialog')!.open).toBe(true);
    click(element, 'cancel');
    await fixture.whenStable();

    expect(element.querySelector('dialog')!.open).toBe(false);
    http.expectNone('/api/auth/antiforgery');
  });

  it('meldet nach der Bestätigung ab und führt zur Anmeldung', async () => {
    const { fixture, element, http } = await render(SignOutEverywhereSection);
    const navigate = vi.spyOn(TestBed.inject(Router), 'navigate').mockResolvedValue(true);
    const clear = vi.spyOn(TestBed.inject(SessionService), 'clear');

    click(element, 'sign-out-everywhere');
    click(element, 'confirm');
    await settle();
    expectPost(http, '/api/auth/sign-out-everywhere').flush(null);
    await fixture.whenStable();

    expect(clear).toHaveBeenCalled();
    expect(navigate).toHaveBeenCalledWith(['/login'], { queryParams: { signedOut: 'everywhere' } });
  });

  it('bleibt bei einem Fehler angemeldet und meldet ihn', async () => {
    const { fixture, element, http } = await render(SignOutEverywhereSection);
    const clear = vi.spyOn(TestBed.inject(SessionService), 'clear');

    click(element, 'sign-out-everywhere');
    click(element, 'confirm');
    await settle();
    expectPost(http, '/api/auth/sign-out-everywhere').flush(null, { status: 500, statusText: 'x' });
    await fixture.whenStable();

    expect(clear).not.toHaveBeenCalled();
    expect(element.querySelector('[role="alert"]')).not.toBeNull();
  });

  it('sagt auf der Anmeldeseite, dass überall abgemeldet wurde', async () => {
    TestBed.overrideProvider(ActivatedRoute, {
      useValue: { snapshot: { queryParamMap: convertToParamMap({ signedOut: 'everywhere' }) } },
    });
    const { element } = await render(LoginPage);

    expect(element.querySelector('[data-test="signed-out"]')?.textContent).toContain('überall abgemeldet');
  });
});
