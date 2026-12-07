import { HttpErrorResponse } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, ElementRef, inject, signal, viewChild } from '@angular/core';
import { Router } from '@angular/router';
import { TranslocoDirective } from '@jsverse/transloco';
import { AuthApi } from '../../core/auth-api';
import { errorKeys } from '../../core/error-keys';
import { SessionService } from '../../core/session.service';

@Component({
  selector: 'app-sign-out-everywhere-section',
  imports: [TranslocoDirective],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <section class="panel" aria-labelledby="sign-out-everywhere-heading" *transloco="let t">
      <h2 id="sign-out-everywhere-heading">{{ t('signOutEverywhere.title') }}</h2>
      <p>{{ t('signOutEverywhere.explanation') }}</p>
      @if (errors().length) {
        <div class="alert theme-danger" role="alert">
          @for (key of errors(); track key) {
            <p class="mb-0">{{ t(key) }}</p>
          }
        </div>
      }
      <button type="button" class="btn-outline theme-danger" data-test="sign-out-everywhere" [disabled]="busy()"
        (click)="ask()">
        {{ t('signOutEverywhere.action') }}
      </button>

      <dialog #dialog class="dialog" aria-labelledby="sign-out-everywhere-title">
        <div class="dialog-header">
          <h3 class="dialog-title" id="sign-out-everywhere-title">{{ t('signOutEverywhere.confirmTitle') }}</h3>
        </div>
        <div class="dialog-body">
          <p class="mb-0">{{ t('signOutEverywhere.warning') }}</p>
        </div>
        <div class="dialog-footer">
          <button type="button" class="btn-solid theme-secondary" data-test="cancel" (click)="close()">
            {{ t('twoFactor.cancel') }}
          </button>
          <button type="button" class="btn-solid theme-danger" data-test="confirm" (click)="confirm()">
            {{ t('signOutEverywhere.action') }}
          </button>
        </div>
      </dialog>
    </section>
  `,
})
export class SignOutEverywhereSection {
  private readonly api = inject(AuthApi);
  private readonly sessions = inject(SessionService);
  private readonly router = inject(Router);
  private readonly dialog = viewChild<ElementRef<HTMLDialogElement>>('dialog');

  protected readonly busy = signal(false);
  protected readonly errors = signal<string[]>([]);

  protected ask(): void {
    this.errors.set([]);
    this.dialog()?.nativeElement.showModal();
  }

  protected close(): void {
    this.dialog()?.nativeElement.close();
  }

  protected confirm(): void {
    this.close();
    this.busy.set(true);
    this.api.post('/api/auth/sign-out-everywhere', {}).subscribe({
      next: () => {
        this.sessions.clear();
        void this.router.navigate(['/login'], { queryParams: { signedOut: 'everywhere' } });
      },
      error: (error: HttpErrorResponse) => {
        this.busy.set(false);
        this.errors.set(errorKeys(error));
      },
    });
  }
}
