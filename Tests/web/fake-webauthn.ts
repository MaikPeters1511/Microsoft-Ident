import { WebAuthn } from '../../src/web/src/app/core/web-authn';

/** Ersetzt die Browser-Funktionen; Antworten werden vom Test gesteuert. */
export class FakeWebAuthn implements WebAuthn {
  isSupported = true;
  conditional = false;
  readonly gets: { mediation?: string; signal?: AbortSignal; resolve: (v: string) => void; reject: (e: unknown) => void }[] = [];
  readonly creates: { resolve: (v: string) => void; reject: (e: unknown) => void }[] = [];

  supported(): boolean {
    return this.isSupported;
  }

  conditionalAvailable(): Promise<boolean> {
    return Promise.resolve(this.conditional);
  }

  get(_options: unknown, mediation?: CredentialMediationRequirement, signal?: AbortSignal): Promise<string> {
    return new Promise((resolve, reject) => {
      this.gets.push({ mediation, signal, resolve, reject });
      if (signal?.aborted) reject(new DOMException('aborted', 'AbortError'));
      signal?.addEventListener('abort', () => reject(new DOMException('aborted', 'AbortError')));
    });
  }

  create(): Promise<string> {
    return new Promise((resolve, reject) => this.creates.push({ resolve, reject }));
  }
}

/** Lässt anstehende Promise-Ketten ablaufen. */
export const settle = () => new Promise<void>((resolve) => setTimeout(resolve));
