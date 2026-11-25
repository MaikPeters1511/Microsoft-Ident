import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { TranslocoDirective } from '@jsverse/transloco';
import { SessionService } from '../../core/session.service';

// Platzhalter; Einstellungen folgen mit der Profil-Stufe.
@Component({
  selector: 'app-profile-page',
  imports: [TranslocoDirective],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <ng-container *transloco="let t">
      <h1>{{ t('profile.title') }}</h1>
      @if (sessions.session(); as session) {
        <p>{{ t('profile.signedInAs') }} <strong>{{ session.email }}</strong></p>
      }
    </ng-container>
  `,
})
export class ProfilePage {
  protected readonly sessions = inject(SessionService);
}
