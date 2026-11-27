import { HttpErrorResponse } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { NonNullableFormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { TranslocoDirective } from '@jsverse/transloco';
import { AuthApi } from '../../core/auth-api';
import { errorKeys } from '../../core/error-keys';
import { FocusInvalidDirective } from '../../core/focus-invalid.directive';

@Component({
  selector: 'app-password-section',
  imports: [FocusInvalidDirective, ReactiveFormsModule, TranslocoDirective],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <section class="panel" aria-labelledby="password-heading" *transloco="let t">
      <h2 id="password-heading">{{ t('profile.passwordTitle') }}</h2>
      @if (errors().length) {
        <div class="alert theme-danger" role="alert">
          @for (key of errors(); track key) {
            <p class="mb-0">{{ t(key) }}</p>
          }
        </div>
      }
      <form appFocusInvalid [formGroup]="form" (ngSubmit)="change()" data-test="password-form" novalidate>
        <div class="mb-3">
          <label class="form-label" for="currentPassword">{{ t('profile.currentPassword') }}</label>
          <input id="currentPassword" type="password" class="form-control" formControlName="currentPassword"
            autocomplete="current-password" [attr.aria-invalid]="invalid('currentPassword')"
            [attr.aria-describedby]="invalid('currentPassword') ? 'currentPassword-error' : null" />
          @if (invalid('currentPassword')) {
            <p id="currentPassword-error" class="fg-danger">{{ t('errors.password.required') }}</p>
          }
        </div>
        <div class="mb-3">
          <label class="form-label" for="newPassword">{{ t('reset.newPassword') }}</label>
          <input id="newPassword" type="password" class="form-control" formControlName="newPassword"
            autocomplete="new-password" [attr.aria-invalid]="invalid('newPassword')"
            [attr.aria-describedby]="invalid('newPassword') ? 'newPassword-error' : null" />
          @if (invalid('newPassword')) {
            <p id="newPassword-error" class="fg-danger">{{ t('errors.password.tooShort') }}</p>
          }
        </div>
        <button type="submit" class="btn-solid theme-primary" [disabled]="busy()">{{ t('profile.changePassword') }}</button>
      </form>
      <p role="status">{{ changed() ? t('profile.passwordChanged') : '' }}</p>
    </section>
  `,
})
export class PasswordSection {
  private readonly api = inject(AuthApi);
  protected readonly form = inject(NonNullableFormBuilder).group({
    currentPassword: ['', [Validators.required, Validators.maxLength(128)]],
    newPassword: ['', [Validators.required, Validators.minLength(12), Validators.maxLength(128)]],
  });
  protected readonly submitted = signal(false);
  protected readonly busy = signal(false);
  protected readonly changed = signal(false);
  protected readonly errors = signal<string[]>([]);

  protected invalid(name: 'currentPassword' | 'newPassword'): boolean {
    return this.submitted() && this.form.controls[name].invalid;
  }

  protected change(): void {
    this.submitted.set(true);
    this.changed.set(false);
    if (this.form.invalid) return;
    this.busy.set(true);
    this.errors.set([]);
    this.api.post('/api/auth/change-password', this.form.getRawValue()).subscribe({
      next: () => {
        this.busy.set(false);
        this.submitted.set(false);
        this.form.reset();
        this.changed.set(true);
      },
      error: (error: HttpErrorResponse) => {
        this.busy.set(false);
        this.errors.set(errorKeys(error));
      },
    });
  }
}
