import { HttpClient, HttpErrorResponse } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, ElementRef, inject, signal, viewChild } from '@angular/core';
import { Router } from '@angular/router';
import { TranslocoDirective } from '@jsverse/transloco';
import { AuthApi } from '../../core/auth-api';
import { errorKeys } from '../../core/error-keys';
import { SessionService } from '../../core/session.service';
import { ReauthenticationNotice, needsReauthentication } from './reauthentication-notice.component';

@Component({
  selector: 'app-account-section',
  imports: [TranslocoDirective, ReauthenticationNotice],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <section class="panel" aria-labelledby="account-heading" *transloco="let t">
      <h2 id="account-heading">{{ t('account.title') }}</h2>

      @if (reauthentication()) {
        <app-reauthentication-notice />
      }
      @if (errors().length) {
        <div class="alert theme-danger" role="alert">
          @for (key of errors(); track key) {
            <p class="mb-0">{{ t(key) }}</p>
          }
        </div>
      }

      <h3>{{ t('account.export.title') }}</h3>
      <p>{{ t('account.export.explanation') }}</p>
      <button type="button" class="btn-outline theme-primary" data-test="export" [disabled]="busy()"
        (click)="download()">
        {{ t('account.export.action') }}
      </button>

      <h3 class="mt-4">{{ t('account.delete.title') }}</h3>
      <p>{{ t('account.delete.explanation') }}</p>
      <button type="button" class="btn-outline theme-danger" data-test="delete" [disabled]="busy()" (click)="ask()">
        {{ t('account.delete.action') }}
      </button>

      <dialog #dialog class="dialog" aria-labelledby="delete-account-title">
        <div class="dialog-header">
          <h3 class="dialog-title" id="delete-account-title">{{ t('account.delete.confirmTitle') }}</h3>
        </div>
        <div class="dialog-body">
          <p class="mb-0">{{ t('account.delete.warning') }}</p>
        </div>
        <div class="dialog-footer">
          <!-- Der Fokus liegt zuerst auf dem sicheren Knopf. -->
          <button type="button" class="btn-solid theme-secondary" data-test="cancel" autofocus (click)="close()">
            {{ t('twoFactor.cancel') }}
          </button>
          <button type="button" class="btn-solid theme-danger" data-test="confirm" (click)="confirm()">
            {{ t('account.delete.action') }}
          </button>
        </div>
      </dialog>
    </section>
  `,
})
export class AccountSection {
  private readonly http = inject(HttpClient);
  private readonly api = inject(AuthApi);
  private readonly sessions = inject(SessionService);
  private readonly router = inject(Router);
  private readonly dialog = viewChild<ElementRef<HTMLDialogElement>>('dialog');

  protected readonly busy = signal(false);
  protected readonly errors = signal<string[]>([]);
  protected readonly reauthentication = signal(false);

  protected download(): void {
    this.start();
    this.http.get<unknown>('/api/account/export').subscribe({
      next: (data) => {
        this.busy.set(false);
        // Als Datei zum Speichern: Der Server liefert JSON, die Datei entsteht erst hier, damit Fehler lesbar bleiben.
        const url = URL.createObjectURL(new Blob([JSON.stringify(data, null, 2)], { type: 'application/json' }));
        const link = document.createElement('a');
        link.href = url;
        link.download = 'account-export.json';
        link.click();
        URL.revokeObjectURL(url);
      },
      error: (error: HttpErrorResponse) => this.fail(error),
    });
  }

  protected ask(): void {
    this.errors.set([]);
    this.reauthentication.set(false);
    this.dialog()?.nativeElement.showModal();
  }

  protected close(): void {
    this.dialog()?.nativeElement.close();
  }

  protected confirm(): void {
    this.close();
    this.start();
    this.api.post('/api/account/deletion', {}).subscribe({
      next: () => {
        this.sessions.clear();
        void this.router.navigate(['/login'], { queryParams: { deletion: 'requested' } });
      },
      error: (error: HttpErrorResponse) => this.fail(error),
    });
  }

  private start(): void {
    this.busy.set(true);
    this.errors.set([]);
    this.reauthentication.set(false);
  }

  private fail(error: HttpErrorResponse): void {
    this.busy.set(false);
    if (needsReauthentication(error)) this.reauthentication.set(true);
    else this.errors.set(errorKeys(error));
  }
}
