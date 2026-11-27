import { HttpErrorResponse } from '@angular/common/http';
import {
  ChangeDetectionStrategy, Component, ElementRef, Injector, OnInit, afterNextRender, inject, signal, viewChild,
} from '@angular/core';
import { NonNullableFormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { TranslocoDirective } from '@jsverse/transloco';
import { errorKeys } from '../../core/error-keys';
import { RegistrationApiService } from './registration-api.service';
import { FocusInvalidDirective } from '../../core/focus-invalid.directive';

@Component({
  selector: 'app-confirm-email-page',
  imports: [FocusInvalidDirective, ReactiveFormsModule, RouterLink, TranslocoDirective],
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { class: 'panel auth-page' },
  templateUrl: './confirm-email.page.html',
})
export class ConfirmEmailPage implements OnInit {
  private readonly api = inject(RegistrationApiService);
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  private readonly injector = inject(Injector);
  private readonly heading = viewChild.required<ElementRef<HTMLElement>>('heading');
  private accountId = '';
  private token = '';

  private readonly forms = inject(NonNullableFormBuilder);
  protected readonly confirmForm = this.forms.group({
    password: ['', [Validators.required, Validators.maxLength(128)]],
  });
  protected readonly resendForm = this.forms.group({
    email: ['', [Validators.required, Validators.email]],
  });
  protected readonly state = signal<'editing' | 'confirmed' | 'invalidLink'>('editing');
  protected readonly submitted = signal(false);
  protected readonly busy = signal(false);
  protected readonly resent = signal(false);
  protected readonly errors = signal<string[]>([]);

  ngOnInit(): void {
    const params = this.route.snapshot.queryParamMap;
    this.accountId = params.get('accountId') ?? '';
    this.token = params.get('token') ?? '';
    // Das Token soll weder in der Adresszeile noch im Verlauf bleiben.
    void this.router.navigate([], { relativeTo: this.route, queryParams: {}, replaceUrl: true });
  }

  protected invalid(control: { invalid: boolean }): boolean {
    return this.submitted() && control.invalid;
  }

  // Bewusst erst auf Knopfdruck mit Passwort: Das Öffnen des Links darf nichts bestätigen.
  protected confirm(): void {
    this.submitted.set(true);
    if (this.confirmForm.invalid) return;
    this.start();
    this.api.confirm(this.accountId, this.token, this.confirmForm.getRawValue().password).subscribe({
      next: () => {
        this.busy.set(false);
        this.state.set('confirmed');
        afterNextRender(() => this.heading().nativeElement.focus(), { injector: this.injector });
      },
      error: (error: HttpErrorResponse) => {
        this.busy.set(false);
        this.submitted.set(false);
        this.confirmForm.reset();
        const keys = errorKeys(error);
        if (keys.includes('errors.token.invalid')) this.state.set('invalidLink');
        this.errors.set(keys);
      },
    });
  }

  protected resend(): void {
    this.submitted.set(true);
    if (this.resendForm.invalid) return;
    this.start();
    this.resent.set(false);
    this.api.resend(this.resendForm.getRawValue().email).subscribe({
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
