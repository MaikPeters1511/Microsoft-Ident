import { HttpTestingController } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { firstValueFrom } from 'rxjs';
import { SessionService } from '../../src/web/src/app/core/session.service';
import { expectPost, setup } from './testing';

describe('SessionService', () => {
  beforeEach(setup);

  const service = () => TestBed.inject(SessionService);
  const http = () => TestBed.inject(HttpTestingController);

  it('ist anfangs unbekannt und bei 401 anonym', async () => {
    expect(service().session()).toBeUndefined();

    const loaded = firstValueFrom(service().load());
    http().expectOne('/api/auth/me').flush(null, { status: 401, statusText: 'Unauthorized' });

    expect(await loaded).toBeNull();
    expect(service().session()).toBeNull();
  });

  it('holt vor der Anmeldung das Antiforgery-Token und lädt danach die Sitzung', async () => {
    const done = firstValueFrom(service().signIn('a@example.test', 'geheim'), { defaultValue: undefined });

    const login = expectPost(http(), '/api/auth/login');
    expect(login.request.body).toEqual({ email: 'a@example.test', password: 'geheim' });
    login.flush(null, { status: 204, statusText: 'No Content' });
    http().expectOne('/api/auth/me').flush({ email: 'a@example.test' });
    await done;

    expect(service().session()).toEqual({ email: 'a@example.test' });
  });

  it('ist nach dem Abmelden anonym', async () => {
    const done = firstValueFrom(service().signOut(), { defaultValue: undefined });
    expectPost(http(), '/api/auth/logout').flush(null, { status: 204, statusText: 'No Content' });
    await done;

    expect(service().session()).toBeNull();
  });
});
