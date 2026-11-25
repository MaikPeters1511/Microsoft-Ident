import { HttpClient } from '@angular/common/http';
import { Injectable, inject, signal } from '@angular/core';
import { Observable, catchError, map, of, switchMap, tap } from 'rxjs';
import { AuthApi } from './auth-api';

export interface Session {
  email: string;
}

/** undefined: noch unbekannt, null: nicht angemeldet. */
export type SessionState = Session | null | undefined;

@Injectable({ providedIn: 'root' })
export class SessionService {
  private readonly http = inject(HttpClient);
  private readonly api = inject(AuthApi);
  private readonly _session = signal<SessionState>(undefined);
  readonly session = this._session.asReadonly();

  load(): Observable<Session | null> {
    return this.http.get<Session>('/api/auth/me').pipe(
      catchError(() => of(null)),
      tap((session) => this._session.set(session)),
    );
  }

  signIn(email: string, password: string): Observable<void> {
    return this.api.post('/api/auth/login', { email, password }).pipe(
      switchMap(() => this.load()),
      map(() => undefined),
    );
  }

  signOut(): Observable<void> {
    return this.api.post('/api/auth/logout', {}).pipe(tap(() => this.clear()));
  }

  clear(): void {
    this._session.set(null);
  }
}
