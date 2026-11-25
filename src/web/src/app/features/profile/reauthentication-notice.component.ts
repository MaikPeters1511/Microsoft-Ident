import { ChangeDetectionStrategy, Component, inject, input, signal } from '@angular/core';
import { Router } from '@angular/router';
import { TranslocoDirective } from '@jsverse/transloco';
import { SessionService } from '../../core/session.service';

@Component({
  selector: 'app-reauthentication-notice',
  imports: [TranslocoDirective],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="alert theme-warning" role="alert" *transloco="let t">
      <p>{{ t('twoFactor.reauthenticate') }}</p>
      @if (failed()) {
        <p>{{ t('errors.unexpected') }}</p>
      }
      <button type="button" class="btn-solid theme-primary" data-test="reauthenticate" (click)="signInAgain()">
        {{ t('twoFactor.signInAgain') }}
      </button>
    </div>
  `,
})
export class ReauthenticationNotice {
  private readonly sessions = inject(SessionService);
  private readonly router = inject(Router);
  readonly returnUrl = input('/profile');
  protected readonly failed = signal(false);

  protected signInAgain(): void {
    this.sessions.signOut().subscribe({
      next: () => void this.router.navigate(['/login'], { queryParams: { returnUrl: this.returnUrl() } }),
      error: () => this.failed.set(true),
    });
  }
}

/** true, wenn der Server eine frische Anmeldung verlangt. */
export const needsReauthentication = (error: { status?: number; error?: { code?: string } }): boolean =>
  error.status === 403 && error.error?.code === 'auth.reauthentication_required';
