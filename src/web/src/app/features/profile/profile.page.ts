import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { TranslocoDirective } from '@jsverse/transloco';
import { SessionService } from '../../core/session.service';
import { DisplayNameSection } from './display-name.section';
import { PasskeysSection } from './passkeys.section';
import { PasswordSection } from './password.section';
import { TwoFactorSection } from './two-factor.section';

@Component({
  selector: 'app-profile-page',
  imports: [TranslocoDirective, DisplayNameSection, PasswordSection, PasskeysSection, TwoFactorSection],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <ng-container *transloco="let t">
      <h1>{{ t('profile.title') }}</h1>
      @if (sessions.session(); as session) {
        <p>{{ t('profile.signedInAs') }} <strong>{{ session.email }}</strong></p>
        <p data-test="roles">
          {{ t('profile.roles') }}
          @for (role of session.roles ?? []; track role) {
            <span>{{ t('roles.' + role) }}{{ $last ? '' : ', ' }}</span>
          }
        </p>
        <app-display-name-section />
        <app-password-section />
        <app-passkeys-section />
        <app-two-factor-section />
      }
    </ng-container>
  `,
})
export class ProfilePage {
  protected readonly sessions = inject(SessionService);
}
