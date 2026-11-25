import { HttpErrorResponse } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, ElementRef, inject, signal, viewChild } from '@angular/core';
import { NonNullableFormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { TranslocoDirective } from '@jsverse/transloco';
import { errorKeys } from '../../core/error-keys';
import { safeReturnUrl } from '../../core/return-url';
import { SessionService } from '../../core/session.service';
import { RegistrationApiService } from '../registration/registration-api.service';

@Component({
  selector: 'app-login-page',
  imports: [ReactiveFormsModule, RouterLink, TranslocoDirective],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './login.page.html',
})
export class LoginPage {
  private readonly sessions = inject(SessionService);
  private readonly registration = inject(RegistrationApiService);
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  private readonly emailInput = viewChild.required<ElementRef<HTMLInputElement>>('emailInput');
  private readonly passwordInput = viewChild.required<ElementRef<HTMLInputElement>>('passwordInput');

  protected readonly form = inject(NonNullableFormBuilder).group({
    email: ['', [Validators.required, Validators.email]],
    password: ['', [Validators.required, Validators.maxLength(128)]],
  });
  protected readonly submitted = signal(false);
  protected readonly busy = signal(false);
  protected readonly errors = signal<string[]>([]);
  protected readonly unconfirmedEmail = signal<string | null>(null);
  protected readonly resent = signal(false);

  protected invalid(name: 'email' | 'password'): boolean {
    return this.submitted() && this.form.controls[name].invalid;
  }

  protected submit(): void {
    this.submitted.set(true);
    if (this.form.invalid) {
      const first = this.form.controls.email.invalid ? this.emailInput() : this.passwordInput();
      first.nativeElement.focus();
      return;
    }
    const { email, password } = this.form.getRawValue();
    this.start();
    this.unconfirmedEmail.set(null);
    this.sessions.signIn(email, password).subscribe({
      next: () => {
        const target = safeReturnUrl(this.route.snapshot.queryParamMap.get('returnUrl'));
        void this.router.navigateByUrl(target);
      },
      error: (error: HttpErrorResponse) => {
        this.busy.set(false);
        this.submitted.set(false);
        this.form.controls.password.reset();
        if (error.status === 403 && error.error?.code === 'account.unconfirmed') this.unconfirmedEmail.set(email);
        else this.errors.set(error.status === 401 ? ['errors.credentials'] : errorKeys(error));
      },
    });
  }

  protected resend(email: string): void {
    this.start();
    this.resent.set(false);
    this.registration.resend(email).subscribe({
      next: () => {
        this.busy.set(false);
        this.resent.set(true);
      },
      error: (error: HttpErrorResponse) => {
        this.busy.set(false);
        this.errors.set(errorKeys(error));
      },
    });
  }

  private start(): void {
    this.busy.set(true);
    this.errors.set([]);
  }
}
