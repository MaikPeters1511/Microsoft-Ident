import { HttpTestingController } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { ActivatedRouteSnapshot, Router, RouterStateSnapshot, UrlTree } from '@angular/router';
import { Observable, firstValueFrom } from 'rxjs';
import { routes } from '../../src/web/src/app/app.routes';
import { startGuard } from '../../src/web/src/app/core/start.guard';
import { setup } from './testing';

describe('Startseite', () => {
  beforeEach(() => setup());
  afterEach(() => vi.restoreAllMocks());

  const open = () => firstValueFrom(TestBed.runInInjectionContext(() =>
    startGuard({} as ActivatedRouteSnapshot, { url: '/' } as RouterStateSnapshot)) as Observable<boolean | UrlTree>);
  const target = (result: boolean | UrlTree) => TestBed.inject(Router).serializeUrl(result as UrlTree);

  it('ist als Route eingetragen', () => {
    const start = routes.find((route) => route.path === '');

    expect(start?.pathMatch).toBe('full');
    expect(start?.canActivate).toEqual([startGuard]);
  });

  it('Startseite ohne Anmeldung', async () => {
    const result = open();
    TestBed.inject(HttpTestingController).expectOne('/api/auth/me').flush(null, { status: 401, statusText: 'x' });

    expect(target(await result)).toBe('/login');
  });

  it('Startseite mit Anmeldung', async () => {
    const result = open();
    TestBed.inject(HttpTestingController).expectOne('/api/auth/me').flush({ email: 'a@example.test' });

    expect(target(await result)).toBe('/profile');
  });
});
