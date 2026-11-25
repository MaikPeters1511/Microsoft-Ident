import { HttpErrorResponse } from '@angular/common/http';
import {
  ChangeDetectionStrategy, Component, ElementRef, afterNextRender, inject, output, signal, viewChild,
} from '@angular/core';
import { NonNullableFormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { TranslocoDirective } from '@jsverse/transloco';
import { errorKeys } from '../../core/error-keys';
import { SessionService } from '../../core/session.service';
import { FocusInvalidDirective } from '../../core/focus-invalid.directive';

@Component({
  selector: 'app-second-factor',
  imports: [FocusInvalidDirective, ReactiveFormsModule, TranslocoDirective],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <ng-container *transloco="let t">
      <p>{{ recovery() ? t('secondFactor.recoveryTitle') : t('secondFactor.title') }}</p>
      @if (errors().length) {
        <div class="alert theme-danger" role="alert">
          @for (key of errors(); track key) {
            <p class="mb-0">{{ t(key) }}</p>
          }
        </div>
      }
      <form appFocusInvalid [formGroup]="form" (ngSubmit)="submit()" novalidate>
        <div class="mb-3">
          <label class="form-label" for="code">
            {{ recovery() ? t('secondFactor.recoveryCode') : t('secondFactor.code') }}
          </label>
          <input #codeInput id="code" type="text" class="form-control" formControlName="code" autocomplete="one-time-code"
            [attr.inputmode]="recovery() ? 'text' : 'numeric'" spellcheck="false" autocapitalize="off"
            [attr.aria-invalid]="invalid()" [attr.aria-describedby]="invalid() ? 'code-error' : null" />
          @if (invalid()) {
            <p id="code-error" class="fg-danger">{{ t('secondFactor.required') }}</p>
          }
        </div>
        <button type="submit" class="btn-solid theme-primary" [disabled]="busy()">{{ t('secondFactor.submit') }}</button>
      </form>
      <p class="mt-3 d-flex flex-wrap gap-3">
        <button type="button" class="btn-link" data-test="toggle-recovery" (click)="toggle()">
          {{ recovery() ? t('secondFactor.useApp') : t('secondFactor.useRecovery') }}
        </button>
        <button type="button" class="btn-link" data-test="restart" (click)="restart.emit()">
          {{ t('secondFactor.restart') }}
        </button>
      </p>
    </ng-container>
  `,
})
export class SecondFactorComponent {
  readonly completed = output<void>();
  readonly restart = output<void>();

  private readonly sessions = inject(SessionService);
  private readonly codeInput = viewChild<ElementRef<HTMLInputElement>>('codeInput');
  protected readonly form = inject(NonNullableFormBuilder).group({
    code: ['', [Validators.required, Validators.maxLength(64)]],
  });
  protected readonly recovery = signal(false);
  protected readonly submitted = signal(false);
  protected readonly busy = signal(false);
  protected readonly errors = signal<string[]>([]);

  constructor() {
    afterNextRender(() => this.codeInput()?.nativeElement.focus());
  }

  protected invalid(): boolean {
    return this.submitted() && this.form.controls.code.invalid;
  }

  protected toggle(): void {
    this.recovery.update((value) => !value);
    this.form.reset();
    this.submitted.set(false);
    this.errors.set([]);
    this.codeInput()?.nativeElement.focus();
  }

  protected submit(): void {
    this.submitted.set(true);
    if (this.form.invalid) return;
    this.busy.set(true);
    this.errors.set([]);
    this.sessions.completeSecondFactor(this.form.getRawValue().code.trim(), this.recovery()).subscribe({
      next: () => this.completed.emit(),
      error: (error: HttpErrorResponse) => {
        this.busy.set(false);
        this.submitted.set(false);
        this.form.reset();
        this.errors.set(error.status === 401 ? ['secondFactor.failed'] : errorKeys(error));
      },
    });
  }
}
