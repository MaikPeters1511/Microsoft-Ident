import { HttpErrorResponse, HttpInterceptorFn } from '@angular/common/http';
import { inject } from '@angular/core';
import { CanActivateFn, Router } from '@angular/router';
import { catchError, map, of, throwError } from 'rxjs';
import { SessionService } from './session.service';

/** Rein für die Bedienung; geschützt wird auf dem Server. */
export const authGuard: CanActivateFn = (_route, state) => {
  const sessions = inject(SessionService);
  const router = inject(Router);
  const current = sessions.session();
  return (current ? of(current) : sessions.load()).pipe(
    map((session) => !!session || router.createUrlTree(['/login'], { queryParams: { returnUrl: state.url } })),
  );
};

// Bei diesen Aufrufen ist 401 eine normale Antwort, die der Aufrufer behandelt.
const handledByCaller = [
  '/api/auth/me', '/api/auth/login', '/api/auth/login/two-factor', '/api/auth/login/recovery-code',
  '/api/auth/passkeys/sign-in',
];

/** Einzige Stelle, die eine abgelaufene Sitzung behandelt. */
export const sessionExpiredInterceptor: HttpInterceptorFn = (request, next) => {
  const sessions = inject(SessionService);
  const router = inject(Router);
  return next(request).pipe(
    catchError((error: HttpErrorResponse) => {
      if (error.status === 401 && !handledByCaller.includes(request.url)) {
        sessions.clear();
        void router.navigate(['/login'], { queryParams: { returnUrl: router.url } });
      }
      return throwError(() => error);
    }),
  );
};
