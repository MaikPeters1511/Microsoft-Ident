import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable, switchMap } from 'rxjs';

@Injectable({ providedIn: 'root' })
export class AuthApi {
  private readonly http = inject(HttpClient);

  /** Frisches Antiforgery-Token vor jedem POST (es ist an die Sitzung gebunden). */
  post(url: string, body: unknown): Observable<void> {
    return this.http.get('/api/auth/antiforgery').pipe(switchMap(() => this.http.post<void>(url, body)));
  }
}
