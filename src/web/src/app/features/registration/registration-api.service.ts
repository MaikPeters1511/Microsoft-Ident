import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable, switchMap } from 'rxjs';

export interface Registration {
  email: string;
  password: string;
  language: string;
  theme: string;
}

@Injectable({ providedIn: 'root' })
export class RegistrationApiService {
  private readonly http = inject(HttpClient);

  register(body: Registration): Observable<void> {
    return this.post('/api/auth/register', body);
  }

  confirm(accountId: string, token: string): Observable<void> {
    return this.post('/api/auth/confirm-email', { accountId, token });
  }

  resend(email: string): Observable<void> {
    return this.post('/api/auth/resend-confirmation', { email });
  }

  // Frisches Antiforgery-Token vor jedem POST; Angular setzt daraus den Header.
  private post(url: string, body: unknown): Observable<void> {
    return this.http.get('/api/auth/antiforgery').pipe(switchMap(() => this.http.post<void>(url, body)));
  }
}
