import { provideHttpClient, withInterceptors, HttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { ActivatedRouteSnapshot, Router, RouterStateSnapshot, UrlTree, provideRouter } from '@angular/router';
import { Observable, firstValueFrom } from 'rxjs';
import { authGuard, sessionExpiredInterceptor } from '../../src/web/src/app/core/auth.guard';
import { SessionService } from '../../src/web/src/app/core/session.service';

describe('Zugriffsschutz', () => {
  beforeEach(() => TestBed.configureTestingModule({
    providers: [
      provideRouter([]),
      provideHttpClient(withInterceptors([sessionExpiredInterceptor])),
      provideHttpClientTesting(),
    ],
  }));

  const guard = () => firstValueFrom(TestBed.runInInjectionContext(() =>
    authGuard({} as ActivatedRouteSnapshot, { url: '/profile' } as RouterStateSnapshot)) as Observable<boolean | UrlTree>);

  it('lässt eine gültige Sitzung durch', async () => {
    const result = guard();
    TestBed.inject(HttpTestingController).expectOne('/api/auth/me').flush({ email: 'a@example.test' });
    expect(await result).toBe(true);
  });

  it('führt ohne Sitzung zur Anmeldung und merkt sich das Ziel', async () => {
    const result = guard();
    TestBed.inject(HttpTestingController).expectOne('/api/auth/me')
      .flush(null, { status: 401, statusText: 'Unauthorized' });

    expect(TestBed.inject(Router).serializeUrl(await result as UrlTree)).toBe('/login?returnUrl=%2Fprofile');
  });

  it('beendet bei 401 eines geschützten Aufrufs die Sitzung zentral', () => {
    const clear = vi.spyOn(TestBed.inject(SessionService), 'clear');
    const navigate = vi.spyOn(TestBed.inject(Router), 'navigate').mockResolvedValue(true);

    TestBed.inject(HttpClient).get('/api/profile').subscribe({ error: () => undefined });
    TestBed.inject(HttpTestingController).expectOne('/api/profile')
      .flush(null, { status: 401, statusText: 'Unauthorized' });

    expect(clear).toHaveBeenCalled();
    expect(navigate).toHaveBeenCalledWith(['/login'], expect.anything());
  });

  it.each(['/api/auth/me', '/api/auth/login', '/api/auth/login/two-factor', '/api/auth/login/recovery-code', '/api/auth/passkeys/sign-in'])('lässt 401 von %s beim Aufrufer', (url) => {
    const navigate = vi.spyOn(TestBed.inject(Router), 'navigate').mockResolvedValue(true);

    TestBed.inject(HttpClient).get(url).subscribe({ error: () => undefined });
    TestBed.inject(HttpTestingController).expectOne(url).flush(null, { status: 401, statusText: 'Unauthorized' });

    expect(navigate).not.toHaveBeenCalled();
  });
});
