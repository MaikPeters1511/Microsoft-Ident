import { inject } from '@angular/core';
import { CanActivateFn, Router } from '@angular/router';
import { map, of } from 'rxjs';
import { SessionService } from './session.service';

/** Die Startseite hat keinen eigenen Inhalt: Sie führt zum Profil oder zur Anmeldung. */
export const startGuard: CanActivateFn = () => {
  const sessions = inject(SessionService);
  const router = inject(Router);
  const current = sessions.session();
  return (current ? of(current) : sessions.load()).pipe(
    map((session) => router.createUrlTree([session ? '/profile' : '/login'])),
  );
};
