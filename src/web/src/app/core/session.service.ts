import { HttpClient } from '@angular/common/http';
import { Injectable, computed, inject, signal } from '@angular/core';
import { Observable, catchError, map, of, switchMap, tap } from 'rxjs';
import { AuthApi } from './auth-api';
import type { AppLanguage, AppTheme } from './preferences.service';

export interface Session {
  email: string;
  displayName: string | null;
  language: AppLanguage;
  theme: AppTheme;
  /** Wird geprüft, bevor es gilt: siehe AccountPreferences. */
  colorTheme?: string;
  roles?: string[];
}

/** undefined: noch unbekannt, null: nicht angemeldet. */
export type SessionState = Session | null | undefined;

export type SignInResult = 'signedIn' | 'secondFactor';

@Injectable({ providedIn: 'root' })
export class SessionService {
  private readonly http = inject(HttpClient);
  private readonly api = inject(AuthApi);
  private readonly _session = signal<SessionState>(undefined);
  readonly session = this._session.asReadonly();
  /** Nur für die Anzeige; geschützt wird auf dem Server. */
  readonly isAdministrator = computed(() => this._session()?.roles?.includes('Administrator') ?? false);

  load(): Observable<Session | null> {
    return this.http.get<Session>('/api/auth/me').pipe(
      catchError(() => of(null)),
      tap((session) => this._session.set(session)),
    );
  }

  signIn(email: string, password: string): Observable<SignInResult> {
    return this.api.post<{ twoFactorRequired?: boolean } | null>('/api/auth/login', { email, password }).pipe(
      switchMap((answer) => (answer?.twoFactorRequired ? of<SignInResult>('secondFactor') : this.loadSignedIn())),
    );
  }

  completeSecondFactor(code: string, isRecoveryCode: boolean): Observable<SignInResult> {
    const url = isRecoveryCode ? '/api/auth/login/recovery-code' : '/api/auth/login/two-factor';
    return this.api.post(url, { code }).pipe(switchMap(() => this.loadSignedIn()));
  }

  signOut(): Observable<void> {
    return this.api.post('/api/auth/logout', {}).pipe(tap(() => this.clear()));
  }

  /** Übernimmt gespeicherte Änderungen, ohne die Sitzung neu zu laden. */
  update(changes: Partial<Session>): void {
    this._session.update((session) => (session ? { ...session, ...changes } : session));
  }

  clear(): void {
    this._session.set(null);
  }

  private loadSignedIn(): Observable<SignInResult> {
    return this.load().pipe(map(() => 'signedIn' as const));
  }
}
