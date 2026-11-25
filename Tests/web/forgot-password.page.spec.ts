import { ForgotPasswordPage } from '../../src/web/src/app/features/recovery/forgot-password.page';
import { expectPost, render, setup, submit, type } from './testing';

describe('ForgotPasswordPage', () => {
  beforeEach(setup);
  afterEach(() => {
    document.body.replaceChildren();
    vi.restoreAllMocks();
  });

  it('sendet eine ungültige Adresse nicht', async () => {
    const { fixture, element, http } = await render(ForgotPasswordPage);
    await type(fixture, '#email', 'keine-adresse');
    await submit(fixture);
    http.expectNone('/api/auth/antiforgery');
    expect(element.querySelector('#email')?.getAttribute('aria-invalid')).toBe('true');
  });

  it('zeigt nach dem Anfordern immer denselben Hinweis', async () => {
    const { fixture, element, http } = await render(ForgotPasswordPage);
    await type(fixture, '#email', 'a@example.test');
    await submit(fixture);
    const request = expectPost(http, '/api/auth/forgot-password');
    expect(request.request.body).toEqual({ email: 'a@example.test' });
    request.flush(null, { status: 202, statusText: 'Accepted' });
    await fixture.whenStable();

    expect(element.querySelector('[role="status"]')?.textContent)
      .toContain('Falls ein bestätigtes Konto besteht, wurde ein Link gesendet.');
  });

  it('meldet zu viele Anfragen', async () => {
    const { fixture, element, http } = await render(ForgotPasswordPage);
    await type(fixture, '#email', 'a@example.test');
    await submit(fixture);
    expectPost(http, '/api/auth/forgot-password').flush(null, { status: 429, statusText: 'x' });
    await fixture.whenStable();
    expect(element.querySelector('[role="alert"]')?.textContent).toContain('Zu viele Anfragen');
  });
});
