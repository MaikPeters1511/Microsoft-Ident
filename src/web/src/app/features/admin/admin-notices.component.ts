import { ChangeDetectionStrategy, Component, input } from '@angular/core';
import { RouterLink } from '@angular/router';
import { TranslocoDirective } from '@jsverse/transloco';
import { ReauthenticationNotice } from '../profile/reauthentication-notice.component';
import { AdminFailure } from './admin-errors';

@Component({
  selector: 'app-admin-notices',
  imports: [TranslocoDirective, ReauthenticationNotice, RouterLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <ng-container *transloco="let t">
      @if (failure(); as current) {
        @if (current.kind === 'reauthentication') {
          <app-reauthentication-notice [returnUrl]="returnUrl()" />
        } @else {
          <div class="alert theme-danger" role="alert">
            @for (key of current.keys; track key) {
              <p class="mb-0">{{ t(key) }}</p>
              @if (key === 'admin.errors.strongRequired') {
                <a routerLink="/profile">{{ t('shell.profile') }}</a>
              }
            }
          </div>
        }
      }
    </ng-container>
  `,
})
export class AdminNotices {
  readonly failure = input<AdminFailure | null>(null);
  readonly returnUrl = input('/admin/users');
}
