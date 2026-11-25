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

  it('bestätigt mit den Werten aus dem Link und meldet den Erfolg', async () => {
    const { fixture, element, http } = await render(ConfirmEmailPage);

    const request = expectPost(http, '/api/auth/confirm-email');
    expect(request.request.body).toEqual({ accountId: 'id-1', token: 'tok-1' });
    request.flush(null, { status: 204, statusText: 'No Content' });
    await fixture.whenStable();

    expect(element.querySelector('[role="status"]')?.textContent).toContain('Dein Konto ist bestätigt');
  });

  it('entfernt das Token aus der Adresszeile', async () => {
    const navigate = vi.spyOn(TestBed.inject(Router), 'navigate').mockResolvedValue(true);

    await render(ConfirmEmailPage);

    expect(navigate).toHaveBeenCalledWith([], expect.objectContaining({ replaceUrl: true, queryParams: {} }));
  });

  it('bietet bei ungültigem Link eine neue Nachricht an', async () => {
    const { fixture, element, http } = await render(ConfirmEmailPage);
    expectPost(http, '/api/auth/confirm-email').flush(null, { status: 400, statusText: 'Bad Request' });
    await fixture.whenStable();
    expect(element.querySelector('[role="alert"]')?.textContent).toContain('Link ist ungültig oder abgelaufen');

    await type(fixture, '#email', 'maria@example.test');
    await submit(fixture);
    expectPost(http, '/api/auth/resend-confirmation').flush(null, { status: 202, statusText: 'Accepted' });
    await fixture.whenStable();

    expect(element.textContent).toContain('erneut gesendet');
  });
});
