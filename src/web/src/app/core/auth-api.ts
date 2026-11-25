import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable, switchMap } from 'rxjs';

@Injectable({ providedIn: 'root' })
export class AuthApi {
  private readonly http = inject(HttpClient);

  post<T = void>(url: string, body: unknown): Observable<T> {
    return this.withToken(() => this.http.post<T>(url, body));
  }

  put(url: string, body: unknown): Observable<void> {
    return this.withToken(() => this.http.put<void>(url, body));
  }

  delete(url: string): Observable<void> {
    return this.withToken(() => this.http.delete<void>(url));
  }

  /** Frisches Antiforgery-Token vor jeder Änderung (es ist an die Sitzung gebunden). */
  private withToken<T>(request: () => Observable<T>): Observable<T> {
    return this.http.get('/api/auth/antiforgery').pipe(switchMap(request));
  }
}
