import { HttpErrorResponse } from '@angular/common/http';

const known = new Set(['email.invalid', 'password.tooShort', 'password.invalid', 'token.invalid', 'password.wrong', 'displayName.invalid', 'code.invalid', 'passkey.invalid', 'passkeyName.invalid']);

/** Bildet API-Fehler auf Übersetzungsschlüssel ab; unbekannte Details werden nie angezeigt. */
export function errorKeys(error: HttpErrorResponse): string[] {
  if (error.status === 429) return ['errors.tooManyRequests'];
  if (error.status === 403 && error.error?.code === 'admin.strong_authentication_required') {
    return ['errors.admin.strongRequired'];
  }
  if (error.status === 403 && error.error?.code === 'auth.strong_sign_in_required') {
    return ['errors.account.strongRequired'];
  }
  if (error.status === 409 && error.error?.code === 'deletion.last_administrator') {
    return ['errors.deletion.lastAdministrator'];
  }
  if (error.status === 409 && error.error?.code === 'admin.last_factor') {
    return ['errors.admin.lastFactor'];
  }
  const codes: unknown = error.status === 400 ? error.error?.errors?.errors : undefined;
  const keys = Array.isArray(codes)
    ? codes.filter((code): code is string => known.has(code)).map((code) => `errors.${code}`)
    : [];
  return keys.length ? keys : ['errors.unexpected'];
}
