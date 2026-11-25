import { InjectionToken } from '@angular/core';

/** Einzige Stelle mit Zugriff auf die WebAuthn-Funktionen des Browsers. */
export interface WebAuthn {
  supported(): boolean;
  conditionalAvailable(): Promise<boolean>;
  /** Liefert die Antwort als JSON für den Server. */
  get(options: unknown, mediation?: CredentialMediationRequirement, signal?: AbortSignal): Promise<string>;
  create(options: unknown): Promise<string>;
}

function serialize(credential: Credential | null): string {
  if (!credential) throw new DOMException('no credential', 'NotAllowedError');
  return JSON.stringify(credential);
}

export const browserWebAuthn: WebAuthn = {
  supported: () =>
    typeof PublicKeyCredential !== 'undefined' &&
    typeof PublicKeyCredential.parseCreationOptionsFromJSON === 'function' &&
    typeof PublicKeyCredential.parseRequestOptionsFromJSON === 'function',
  conditionalAvailable: async () =>
    typeof PublicKeyCredential.isConditionalMediationAvailable === 'function' &&
    (await PublicKeyCredential.isConditionalMediationAvailable()),
  get: async (options, mediation, signal) => {
    const publicKey = PublicKeyCredential.parseRequestOptionsFromJSON(options as PublicKeyCredentialRequestOptionsJSON);
    return serialize(await navigator.credentials.get({ publicKey, mediation, signal }));
  },
  create: async (options) => {
    const publicKey = PublicKeyCredential.parseCreationOptionsFromJSON(options as PublicKeyCredentialCreationOptionsJSON);
    return serialize(await navigator.credentials.create({ publicKey }));
  },
};

export const WEB_AUTHN = new InjectionToken<WebAuthn>('WebAuthn', { providedIn: 'root', factory: () => browserWebAuthn });
