import { HttpErrorResponse } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { NonNullableFormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { TranslocoDirective } from '@jsverse/transloco';
import { AuthApi } from '../../core/auth-api';
import { errorKeys } from '../../core/error-keys';
import { SessionService } from '../../core/session.service';
import { FocusInvalidDirective } from '../../core/focus-invalid.directive';

@Component({
  selector: 'app-display-name-section',
  imports: [FocusInvalidDirective, ReactiveFormsModule, TranslocoDirective],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <section class="panel" aria-labelledby="general-heading" *transloco="let t">
      <h2 id="general-heading">{{ t('profile.general') }}</h2>
      <p>{{ t('profile.preferencesHint') }}</p>
      @if (errors().length) {
        <div class="alert theme-danger" role="alert">
          @for (key of errors(); track key) {
            <p class="mb-0">{{ t(key) }}</p>
          }
        </div>
      }
      <form appFocusInvalid [formGroup]="form" (ngSubmit)="save()" data-test="name-form" novalidate>
        <div class="mb-3">
          <label class="form-label" for="displayName">{{ t('profile.displayName') }}</label>
          <input id="displayName" type="text" class="form-control" formControlName="displayName" autocomplete="nickname"
            [attr.aria-invalid]="form.controls.displayName.invalid"
            [attr.aria-describedby]="form.controls.displayName.invalid ? 'displayName-error' : null" />
          @if (form.controls.displayName.invalid) {
            <p id="displayName-error" class="fg-danger">{{ t('errors.displayName.invalid') }}</p>
          }
        </div>
        <button type="submit" class="btn-solid theme-primary" [disabled]="busy()">{{ t('profile.save') }}</button>
      </form>
      <p role="status">{{ saved() ? t('profile.saved') : '' }}</p>
    </section>
  `,
})
export class DisplayNameSection {
  private readonly api = inject(AuthApi);
  private readonly sessions = inject(SessionService);
  protected readonly form = inject(NonNullableFormBuilder).group({
    displayName: [this.sessions.session()?.displayName ?? '', [Validators.maxLength(50)]],
  });
  protected readonly busy = signal(false);
  protected readonly saved = signal(false);
  protected readonly errors = signal<string[]>([]);

  protected save(): void {
    this.saved.set(false);
    if (this.form.invalid) return;
    this.busy.set(true);
    this.errors.set([]);
    const displayName = this.form.getRawValue().displayName.trim();
    this.api.put('/api/profile/display-name', { displayName }).subscribe({
      next: () => {
        this.busy.set(false);
        this.saved.set(true);
        this.sessions.update({ displayName: displayName || null });
      },
      error: (error: HttpErrorResponse) => {
        this.busy.set(false);
        this.errors.set(errorKeys(error));
      },
    });
  }
}
