import { HttpErrorResponse } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { AuthApi } from './auth-api';
import { errorKeys } from './error-keys';
import { WEB_AUTHN } from './web-authn';

@Injectable({ providedIn: 'root' })
export class PasskeyService {
  private readonly api = inject(AuthApi);
  private readonly webAuthn = inject(WEB_AUTHN);

  isSupported(): boolean {
    return this.webAuthn.supported();
  }

  supportsConditional(): Promise<boolean> {
    return this.webAuthn.conditionalAvailable();
  }

  async signIn(mediation?: CredentialMediationRequirement, signal?: AbortSignal): Promise<void> {
    const options = await firstValueFrom(this.api.post<unknown>('/api/auth/passkeys/request-options', {}));
    const credentialJson = await this.webAuthn.get(options, mediation, signal);
    await this.send('/api/auth/passkeys/sign-in', { credentialJson });
  }

  async register(): Promise<void> {
    const options = await firstValueFrom(this.api.post<unknown>('/api/auth/passkeys/creation-options', {}));
    const credentialJson = await this.webAuthn.create(options);
    await this.send('/api/auth/passkeys/register', { credentialJson });
  }

  private async send(url: string, body: unknown): Promise<void> {
    await firstValueFrom(this.api.post(url, body), { defaultValue: undefined });
  }
}

/** Verständliche Meldung zu Browser- und Serverfehlern; technische Details werden nie angezeigt. */
export function passkeyErrorKeys(error: unknown): string[] {
  if (error instanceof HttpErrorResponse) {
    if (error.status === 401) return ['passkeys.rejected'];
    if (error.status === 409 && error.error?.code !== 'admin.last_factor') return ['passkeys.limit'];
    return errorKeys(error);
  }
  const name = (error as DOMException | undefined)?.name;
  if (name === 'NotAllowedError' || name === 'AbortError') return ['passkeys.cancelled'];
  if (name === 'InvalidStateError') return ['passkeys.exists'];
  return ['errors.unexpected'];
}
