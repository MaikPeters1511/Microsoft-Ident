import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { firstValueFrom } from 'rxjs';

// Das Antiforgery-Token (Header X-XSRF-TOKEN) ergänzt Angulars XSRF-Unterstützung
// bzw. ein HTTP-Interceptor. Fehlertexte werden in der UI über i18n-Keys (DE/EN) aufgelöst.
@Injectable({ providedIn: 'root' })
export class PasskeyService {
  private readonly http = inject(HttpClient);
  private readonly baseUrl = '/api/auth/passkeys';

  isSupported(): boolean {
    return typeof PublicKeyCredential !== 'undefined'
      && typeof PublicKeyCredential.parseCreationOptionsFromJSON === 'function'
      && typeof PublicKeyCredential.parseRequestOptionsFromJSON === 'function';
  }

  async register(signal?: AbortSignal): Promise<void> {
    const json = await this.fetchOptions('creation-options');
    const publicKey = PublicKeyCredential.parseCreationOptionsFromJSON(json);
    const credential = await navigator.credentials.create({ publicKey, signal });
    await this.submit('register', credential);
  }

  async signIn(mediation?: CredentialMediationRequirement, signal?: AbortSignal): Promise<void> {
    const json = await this.fetchOptions('request-options');
    const publicKey = PublicKeyCredential.parseRequestOptionsFromJSON(json);
    const credential = await navigator.credentials.get({ publicKey, mediation, signal });
    await this.submit('sign-in', credential);
  }

  private fetchOptions<T>(path: string): Promise<T> {
    return firstValueFrom(this.http.post<T>(`${this.baseUrl}/${path}`, null));
  }

  private async submit(path: string, credential: Credential | null): Promise<void> {
    if (!credential) {
      throw new Error('passkey.error.noCredential');
    }
    await firstValueFrom(
      this.http.post<void>(`${this.baseUrl}/${path}`, { credentialJson: JSON.stringify(credential) })
    );
  }
}
