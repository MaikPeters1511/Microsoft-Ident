import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import { AuthApi } from '../../core/auth-api';

export interface AccountSummary {
  id: string;
  email: string;
  displayName: string | null;
  confirmed: boolean;
  roles: string[];
  twoFactorEnabled: boolean;
  blocked: boolean;
}

export interface AccountDetails extends Omit<AccountSummary, 'blocked'> {
  passkeyCount: number;
  blockedAt: string | null;
  lockedOutUntil: string | null;
}

export interface AccountPage {
  items: AccountSummary[];
  page: number;
  pageSize: number;
  total: number;
}

export type AdminActionName = 'grant' | 'revoke' | 'block' | 'unblock' | 'resetTwoFactor' | 'resend';

const paths: Record<Exclude<AdminActionName, 'grant' | 'revoke'>, string> = {
  block: 'block', unblock: 'unblock', resetTwoFactor: 'reset-two-factor', resend: 'resend-confirmation',
};

@Injectable({ providedIn: 'root' })
export class AdminService {
  private readonly http = inject(HttpClient);
  private readonly api = inject(AuthApi);
  private readonly base = '/api/admin/users';

  /** POST, damit Suchbegriffe nicht in URLs und Logs landen. */
  search(search: string, page: number): Observable<AccountPage> {
    return this.api.post<AccountPage>(`${this.base}/search`, { search, page });
  }

  details(id: string): Observable<AccountDetails> {
    return this.http.get<AccountDetails>(this.url(id));
  }

  act(id: string, action: AdminActionName): Observable<void> {
    if (action === 'grant') return this.api.put(`${this.url(id)}/administrator`, {});
    if (action === 'revoke') return this.api.delete(`${this.url(id)}/administrator`);
    return this.api.post(`${this.url(id)}/${paths[action]}`, {});
  }

  private url(id: string): string {
    return `${this.base}/${encodeURIComponent(id)}`;
  }
}
