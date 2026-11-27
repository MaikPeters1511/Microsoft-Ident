import { HttpErrorResponse } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { NonNullableFormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { TranslocoDirective } from '@jsverse/transloco';
import { AuthApi } from '../../core/auth-api';
import { errorKeys } from '../../core/error-keys';
import { FocusInvalidDirective } from '../../core/focus-invalid.directive';

@Component({
  selector: 'app-forgot-password-page',
  imports: [FocusInvalidDirective, ReactiveFormsModule, TranslocoDirective],
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { class: 'panel auth-page' },
  templateUrl: './forgot-password.page.html',
})
export class ForgotPasswordPage {
  private readonly api = inject(AuthApi);

  protected readonly form = inject(NonNullableFormBuilder).group({
    email: ['', [Validators.required, Validators.email]],
  });
  protected readonly submitted = signal(false);
  protected readonly busy = signal(false);
  protected readonly sent = signal(false);
  protected readonly errors = signal<string[]>([]);

  protected invalid(): boolean {
    return this.submitted() && this.form.controls.email.invalid;
  }

  protected submit(): void {
    this.submitted.set(true);
    if (this.form.invalid) return;
    this.busy.set(true);
    this.sent.set(false);
    this.errors.set([]);
    this.api.post('/api/auth/forgot-password', this.form.getRawValue()).subscribe({
      next: () => {
        this.busy.set(false);
        this.sent.set(true);
      },
      error: (error: HttpErrorResponse) => {
        this.busy.set(false);
        this.errors.set(errorKeys(error));
      },
    });
  }
}
