import { HttpErrorResponse } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, ElementRef, inject, signal, viewChild } from '@angular/core';
import { NonNullableFormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { TranslocoDirective } from '@jsverse/transloco';
import { errorKeys } from '../../core/error-keys';
import { safeReturnUrl } from '../../core/return-url';
import { SessionService } from '../../core/session.service';
import { RegistrationApiService } from '../registration/registration-api.service';
import { PasskeySignInComponent } from './passkey-sign-in.component';
import { SecondFactorComponent } from './second-factor.component';

@Component({
  selector: 'app-login-page',
  imports: [ReactiveFormsModule, RouterLink, TranslocoDirective, SecondFactorComponent, PasskeySignInComponent],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './login.page.html',
})
export class LoginPage {
  private readonly sessions = inject(SessionService);
  private readonly registration = inject(RegistrationApiService);
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  private readonly emailInput = viewChild<ElementRef<HTMLInputElement>>('emailInput');
  private readonly passwordInput = viewChild<ElementRef<HTMLInputElement>>('passwordInput');

  private readonly passkeySignIn = viewChild(PasskeySignInComponent);

  protected readonly form = inject(NonNullableFormBuilder).group({
    email: ['', [Validators.required, Validators.email]],
    password: ['', [Validators.required, Validators.maxLength(128)]],
  });
  protected readonly submitted = signal(false);
  protected readonly busy = signal(false);
  protected readonly errors = signal<string[]>([]);
  protected readonly unconfirmedEmail = signal<string | null>(null);
  protected readonly resent = signal(false);
  protected readonly secondFactor = signal(false);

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
    this.unconfirmedEmail.set(null);
    // Erst die Passkey-Anfrage beenden; ohne laufende Anfrage geht es sofort weiter.
    const waiting = this.passkeySignIn()?.stop();
    if (waiting) void waiting.then(() => this.signIn(email, password));
    else this.signIn(email, password);
  }

  private signIn(email: string, password: string): void {
    this.sessions.signIn(email, password).subscribe({
      next: (result) => {
        if (result === 'signedIn') return this.continue();
        // Das Passwort wird nach diesem Schritt nicht mehr gebraucht.
        this.busy.set(false);
        this.submitted.set(false);
        this.form.controls.password.reset();
        this.secondFactor.set(true);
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

  protected continue(): void {
    void this.router.navigateByUrl(safeReturnUrl(this.route.snapshot.queryParamMap.get('returnUrl')));
  }

  /** Wie nach dem Passwort: erst die Sitzung laden, dann weiter. */
  protected afterPasskey(): void {
    this.sessions.load().subscribe(() => this.continue());
  }

  protected restart(): void {
    this.secondFactor.set(false);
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
