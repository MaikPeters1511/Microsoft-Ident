import { HttpClient, HttpErrorResponse } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, ElementRef, inject, signal, viewChild } from '@angular/core';
import { NonNullableFormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { TranslocoDirective } from '@jsverse/transloco';
import { Observable } from 'rxjs';
import { AuthApi } from '../../core/auth-api';
import { errorKeys } from '../../core/error-keys';
import { QrCodeComponent } from './qr-code.component';
import { ReauthenticationNotice, needsReauthentication } from './reauthentication-notice.component';
import { FocusInvalidDirective } from '../../core/focus-invalid.directive';

interface Status {
  enabled: boolean;
  recoveryCodesLeft: number;
}

interface Setup {
  sharedKey: string;
  uri: string;
}

interface RecoveryCodes {
  recoveryCodes: string[];
}

@Component({
  selector: 'app-two-factor-section',
  imports: [FocusInvalidDirective, ReactiveFormsModule, TranslocoDirective, QrCodeComponent, ReauthenticationNotice],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './two-factor.section.html',
})
export class TwoFactorSection {
  private readonly api = inject(AuthApi);
  private readonly http = inject(HttpClient);
  private readonly dialog = viewChild<ElementRef<HTMLDialogElement>>('dialog');

  protected readonly form = inject(NonNullableFormBuilder).group({
    code: ['', [Validators.required, Validators.maxLength(64)]],
  });
  protected readonly status = signal<Status | null>(null);
  protected readonly codeSubmitted = signal(false);
  protected readonly setup = signal<Setup | null>(null);
  /** Nur bis zur Bestätigung im Speicher; der Server zeigt sie kein zweites Mal. */
  protected readonly codes = signal<string[] | null>(null);
  protected readonly busy = signal(false);
  protected readonly reauthentication = signal(false);
  protected readonly errors = signal<string[]>([]);

  constructor() {
    this.loadStatus();
  }

  protected beginSetup(): void {
    this.run(this.api.post<Setup>('/api/auth/two-factor/setup', {}), (setup) => {
      this.form.reset();
      this.codeSubmitted.set(false);
      this.setup.set(setup);
    });
  }

  protected enable(): void {
    this.codeSubmitted.set(true);
    if (this.form.invalid) return;
    const code = this.form.getRawValue().code.trim();
    this.run(this.api.post<RecoveryCodes>('/api/auth/two-factor/enable', { code }), (result) => {
      this.setup.set(null);
      this.form.reset();
      this.codes.set(result.recoveryCodes);
      this.loadStatus();
    });
  }

  protected regenerate(): void {
    this.run(this.api.post<RecoveryCodes>('/api/auth/two-factor/recovery-codes', {}), (result) => {
      this.codes.set(result.recoveryCodes);
      this.loadStatus();
    });
  }

  protected askToDisable(): void {
    this.dialog()?.nativeElement.showModal();
  }

  protected closeDialog(): void {
    this.dialog()?.nativeElement.close();
  }

  protected disable(): void {
    this.closeDialog();
    this.run(this.api.post('/api/auth/two-factor/disable', {}), () => {
      this.codes.set(null);
      this.loadStatus();
    });
  }

  private loadStatus(): void {
    this.http.get<Status>('/api/auth/two-factor').subscribe({
      next: (status) => this.status.set(status),
      error: (error: HttpErrorResponse) => this.errors.set(errorKeys(error)),
    });
  }

  private run<T>(request: Observable<T>, done: (result: T) => void): void {
    this.busy.set(true);
    this.errors.set([]);
    this.reauthentication.set(false);
    request.subscribe({
      next: (result) => {
        this.busy.set(false);
        done(result);
      },
      error: (error: HttpErrorResponse) => {
        this.busy.set(false);
        if (needsReauthentication(error)) this.reauthentication.set(true);
        else this.errors.set(errorKeys(error));
      },
    });
  }
}
