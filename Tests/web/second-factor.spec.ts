import { TestBed } from '@angular/core/testing';
import { ActivatedRoute, Router, convertToParamMap } from '@angular/router';
import { LoginPage } from '../../src/web/src/app/features/session/login.page';
import { expectPost, render, setup, submit, type } from './testing';

describe('Anmeldung mit zweitem Faktor', () => {
  beforeEach(() => {
    setup();
    TestBed.overrideProvider(ActivatedRoute, { useValue: { snapshot: { queryParamMap: convertToParamMap({}) } } });
  });
  afterEach(() => {
    document.body.replaceChildren();
    vi.restoreAllMocks();
  });

  async function codeStep() {
    const page = await render(LoginPage);
    await type(page.fixture, '#email', 'a@example.test');
    await type(page.fixture, '#password', 'ein-langes-passwort');
    await submit(page.fixture);
    expectPost(page.http, '/api/auth/login').flush({ twoFactorRequired: true });
    await page.fixture.whenStable();
    return page;
  }

  it('zeigt den Codeschritt und behält das Passwort nicht', async () => {
    const { element, http } = await codeStep();

    http.expectNone('/api/auth/me');
    const code = element.querySelector('#code')!;
    expect(code.getAttribute('autocomplete')).toBe('one-time-code');
    expect(code.getAttribute('inputmode')).toBe('numeric');
    expect(document.activeElement?.id).toBe('code');
    expect(element.querySelector('#password')).toBeNull();
  });

  it('meldet mit gültigem Code an', async () => {
    const navigate = vi.spyOn(TestBed.inject(Router), 'navigateByUrl').mockResolvedValue(true);
    const { fixture, http } = await codeStep();

    await type(fixture, '#code', '123456');
    await submit(fixture);
    const request = expectPost(http, '/api/auth/login/two-factor');
    expect(request.request.body).toEqual({ code: '123456' });
    request.flush(null, { status: 204, statusText: 'No Content' });
    http.expectOne('/api/auth/me').flush({ email: 'a@example.test', displayName: null, language: 'de', theme: 'system' });
    await fixture.whenStable();

    expect(navigate).toHaveBeenCalledWith('/profile');
  });

  it('wechselt auf den Wiederherstellungscode', async () => {
    const { fixture, element, http } = await codeStep();

    element.querySelector<HTMLButtonElement>('[data-test="toggle-recovery"]')!.click();
    await fixture.whenStable();
    expect(element.querySelector('#code')?.getAttribute('inputmode')).toBe('text');

    await type(fixture, '#code', 'ABCDE-FGHIJ');
    await submit(fixture);
    expectPost(http, '/api/auth/login/recovery-code').flush(null, { status: 401, statusText: 'x' });
    await fixture.whenStable();

    expect(element.querySelector('[role="alert"]')?.textContent).toContain('Der Code wurde nicht angenommen');
    expect(element.querySelector<HTMLInputElement>('#code')!.value).toBe('');
  });

  it('erlaubt den Neubeginn der Anmeldung', async () => {
    const { fixture, element } = await codeStep();

    element.querySelector<HTMLButtonElement>('[data-test="restart"]')!.click();
    await fixture.whenStable();

    expect(element.querySelector('#password')).not.toBeNull();
    expect(element.querySelector<HTMLInputElement>('#password')!.value).toBe('');
  });
});
