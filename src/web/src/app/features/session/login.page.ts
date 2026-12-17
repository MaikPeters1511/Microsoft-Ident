import { HttpErrorResponse } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, inject, signal, viewChild } from '@angular/core';
import { NonNullableFormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { TranslocoDirective } from '@jsverse/transloco';
import { errorKeys } from '../../core/error-keys';
import { safeReturnUrl } from '../../core/return-url';
import { SessionService } from '../../core/session.service';
import { RegistrationApiService } from '../registration/registration-api.service';
import { PasskeySignInComponent } from './passkey-sign-in.component';
import { SecondFactorComponent } from './second-factor.component';
import { FocusInvalidDirective } from '../../core/focus-invalid.directive';

@Component({
  selector: 'app-login-page',
  imports: [FocusInvalidDirective, ReactiveFormsModule, RouterLink, TranslocoDirective, SecondFactorComponent, PasskeySignInComponent],
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { class: 'panel auth-page' },
  templateUrl: './login.page.html',
})
export class LoginPage {
  private readonly sessions = inject(SessionService);
  private readonly registration = inject(RegistrationApiService);
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  protected readonly signedOutEverywhere = this.route.snapshot.queryParamMap.get('signedOut') === 'everywhere';
  protected readonly deletionRequested = this.route.snapshot.queryParamMap.get('deletion') === 'requested';

  private readonly passkeySignIn = viewChild(PasskeySignInComponent);

  protected readonly form = inject(NonNullableFormBuilder).group({
    email: ['', [Validators.required, Validators.email]],
    password: ['', [Validators.required, Validators.maxLength(128)]],
  });
  protected readonly submitted = signal(false);
  protected readonly busy = signal(false);
  protected readonly errors = signal<string[]>([]);
  /** Nach abgelehnter Anmeldung: für "Bestätigung erneut senden". Ob das Konto unbestätigt ist, bleibt offen. */
  protected readonly rejectedEmail = signal<string | null>(null);
  protected readonly resent = signal(false);
  protected readonly secondFactor = signal(false);

  protected invalid(name: 'email' | 'password'): boolean {
    return this.submitted() && this.form.controls[name].invalid;
  }

  protected submit(): void {
    this.submitted.set(true);
    if (this.form.invalid) return;
    const { email, password } = this.form.getRawValue();
    this.start();
    this.rejectedEmail.set(null);
    this.resent.set(false);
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
        if (error.status === 401) this.rejectedEmail.set(email);
        this.errors.set(error.status === 401 ? ['errors.credentials'] : errorKeys(error));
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
