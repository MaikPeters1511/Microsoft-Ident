import { HttpErrorResponse } from '@angular/common/http';
import { errorKeys } from '../../core/error-keys';
import { needsReauthentication } from '../profile/reauthentication-notice.component';

export type AdminFailure =
  | { kind: 'reauthentication' }
  | { kind: 'messages'; keys: string[] };

const conflicts: Record<string, string> = {
  'admin.self': 'admin.errors.self',
  'admin.unconfirmed': 'admin.errors.unconfirmed',
  'admin.not_applicable': 'admin.errors.notApplicable',
  'admin.no_strong_factor': 'admin.errors.noStrongFactor',
  'admin.target_last_factor': 'admin.errors.targetLastFactor',
};

export function adminFailure(error: HttpErrorResponse): AdminFailure {
  if (needsReauthentication(error)) return { kind: 'reauthentication' };
  const messages = (...keys: string[]): AdminFailure => ({ kind: 'messages', keys });
  if (error.status === 403) {
    return messages(error.error?.code === 'admin.strong_authentication_required'
      ? 'admin.errors.strongRequired' : 'admin.errors.forbidden');
  }
  if (error.status === 404) return messages('admin.errors.notFound');
  if (error.status === 409) return messages(conflicts[error.error?.code] ?? 'errors.unexpected');
  return messages(...errorKeys(error));
}
