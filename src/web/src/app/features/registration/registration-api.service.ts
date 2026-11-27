import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import { AuthApi } from '../../core/auth-api';

export interface Registration {
  email: string;
  password: string;
  language: string;
  theme: string;
  colorTheme: string;
}

@Injectable({ providedIn: 'root' })
export class RegistrationApiService {
  private readonly api = inject(AuthApi);

  register(body: Registration): Observable<void> {
    return this.api.post('/api/auth/register', body);
  }

  confirm(accountId: string, token: string, password: string): Observable<void> {
    return this.api.post('/api/auth/confirm-email', { accountId, token, password });
  }

  resend(email: string): Observable<void> {
    return this.api.post('/api/auth/resend-confirmation', { email });
  }
}
