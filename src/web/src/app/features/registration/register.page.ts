import { HttpErrorResponse } from '@angular/common/http';
import {
  ChangeDetectionStrategy, Component, ElementRef, Injector, afterNextRender, inject, signal, viewChild,
} from '@angular/core';
import { NonNullableFormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { TranslocoDirective } from '@jsverse/transloco';
import { PreferencesService } from '../../core/preferences.service';
import { errorKeys } from '../../core/error-keys';
import { RegistrationApiService } from './registration-api.service';

@Component({
  selector: 'app-register-page',
  imports: [ReactiveFormsModule, TranslocoDirective],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './register.page.html',
})
export class RegisterPage {
  private readonly api = inject(RegistrationApiService);
  private readonly preferences = inject(PreferencesService);
  private readonly injector = inject(Injector);
  private readonly heading = viewChild.required<ElementRef<HTMLElement>>('heading');
  private readonly emailInput = viewChild<ElementRef<HTMLInputElement>>('emailInput');
  private readonly passwordInput = viewChild<ElementRef<HTMLInputElement>>('passwordInput');

  protected readonly form = inject(NonNullableFormBuilder).group({
    email: ['', [Validators.required, Validators.email]],
    password: ['', [Validators.required, Validators.minLength(12), Validators.maxLength(128)]],
  });
  protected readonly submitted = signal(false);
  protected readonly busy = signal(false);
  protected readonly sentTo = signal<string | null>(null);
  protected readonly resent = signal(false);
  protected readonly errors = signal<string[]>([]);

  protected invalid(name: 'email' | 'password'): boolean {
    return this.submitted() && this.form.controls[name].invalid;
  }

  protected submit(): void {
    this.submitted.set(true);
    if (this.form.invalid) {
      const first = this.form.controls.email.invalid ? this.emailInput() : this.passwordInput();
      first?.nativeElement.focus();
      return;
    }
    const { email, password } = this.form.getRawValue();
    this.start();
    this.api
      .register({ email, password, language: this.preferences.language(), theme: this.preferences.theme() })
      .subscribe({
        next: () => {
          this.busy.set(false);
          this.sentTo.set(email);
          this.form.reset();
          afterNextRender(() => this.heading().nativeElement.focus(), { injector: this.injector });
        },
        error: (error: HttpErrorResponse) => this.fail(error),
      });
  }

  protected resend(email: string): void {
    this.start();
    this.resent.set(false);
    this.api.resend(email).subscribe({
      next: () => {
        this.busy.set(false);
        this.resent.set(true);
      },
      error: (error: HttpErrorResponse) => this.fail(error),
    });
  }

  private start(): void {
    this.busy.set(true);
    this.errors.set([]);
  }

  private fail(error: HttpErrorResponse): void {
    this.busy.set(false);
    this.errors.set(errorKeys(error));
  }
}
