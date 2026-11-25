import { HttpErrorResponse } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, OnInit, inject, signal } from '@angular/core';
import { NonNullableFormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { ActivatedRoute, Router } from '@angular/router';
import { TranslocoDirective } from '@jsverse/transloco';
import { errorKeys } from '../../core/error-keys';
import { RegistrationApiService } from './registration-api.service';

@Component({
  selector: 'app-confirm-email-page',
  imports: [ReactiveFormsModule, TranslocoDirective],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './confirm-email.page.html',
})
export class ConfirmEmailPage implements OnInit {
  private readonly api = inject(RegistrationApiService);
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);

  protected readonly form = inject(NonNullableFormBuilder).group({
    email: ['', [Validators.required, Validators.email]],
  });
  protected readonly state = signal<'checking' | 'confirmed' | 'failed'>('checking');
  protected readonly submitted = signal(false);
  protected readonly busy = signal(false);
  protected readonly resent = signal(false);
  protected readonly errors = signal<string[]>([]);

  ngOnInit(): void {
    const params = this.route.snapshot.queryParamMap;
    const accountId = params.get('accountId') ?? '';
    const token = params.get('token') ?? '';
    // Das Token soll weder in der Adresszeile noch im Verlauf bleiben.
    void this.router.navigate([], { relativeTo: this.route, queryParams: {}, replaceUrl: true });

    this.api.confirm(accountId, token).subscribe({
      next: () => this.state.set('confirmed'),
      error: (error: HttpErrorResponse) => {
        this.state.set('failed');
        if (error.status !== 400) this.errors.set(errorKeys(error));
      },
    });
  }

  protected invalid(): boolean {
    return this.submitted() && this.form.controls.email.invalid;
  }

  protected resend(): void {
    this.submitted.set(true);
    if (this.form.invalid) return;
    this.busy.set(true);
    this.resent.set(false);
    this.errors.set([]);
    this.api.resend(this.form.getRawValue().email).subscribe({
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
}
