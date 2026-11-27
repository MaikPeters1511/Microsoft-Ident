import { HttpErrorResponse } from '@angular/common/http';
import {
  ChangeDetectionStrategy, Component, ElementRef, Injector, OnInit, afterNextRender, inject, signal, viewChild,
} from '@angular/core';
import { NonNullableFormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { TranslocoDirective } from '@jsverse/transloco';
import { AuthApi } from '../../core/auth-api';
import { errorKeys } from '../../core/error-keys';
import { SessionService } from '../../core/session.service';
import { FocusInvalidDirective } from '../../core/focus-invalid.directive';

@Component({
  selector: 'app-reset-password-page',
  imports: [FocusInvalidDirective, ReactiveFormsModule, RouterLink, TranslocoDirective],
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { class: 'panel auth-page' },
  templateUrl: './reset-password.page.html',
})
export class ResetPasswordPage implements OnInit {
  private readonly api = inject(AuthApi);
  private readonly sessions = inject(SessionService);
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  private readonly injector = inject(Injector);
  private readonly heading = viewChild.required<ElementRef<HTMLElement>>('heading');
  private accountId = '';
  private token = '';

  protected readonly form = inject(NonNullableFormBuilder).group({
    password: ['', [Validators.required, Validators.minLength(12), Validators.maxLength(128)]],
  });
  protected readonly state = signal<'editing' | 'done' | 'invalidLink'>('editing');
  protected readonly submitted = signal(false);
  protected readonly busy = signal(false);
  protected readonly errors = signal<string[]>([]);

  ngOnInit(): void {
    const params = this.route.snapshot.queryParamMap;
    this.accountId = params.get('accountId') ?? '';
    this.token = params.get('token') ?? '';
    // Das Token soll weder in der Adresszeile noch im Verlauf bleiben.
    void this.router.navigate([], { relativeTo: this.route, queryParams: {}, replaceUrl: true });
  }

  protected invalid(): boolean {
    return this.submitted() && this.form.controls.password.invalid;
  }

  protected submit(): void {
    this.submitted.set(true);
    if (this.form.invalid) return;
    this.busy.set(true);
    this.errors.set([]);
    const body = { accountId: this.accountId, token: this.token, password: this.form.getRawValue().password };
    this.api.post('/api/auth/reset-password', body).subscribe({
      next: () => {
        this.busy.set(false);
        this.sessions.clear(); // der Server beendet bestehende Sitzungen
        this.state.set('done');
        afterNextRender(() => this.heading().nativeElement.focus(), { injector: this.injector });
      },
      error: (error: HttpErrorResponse) => {
        this.busy.set(false);
        const keys = errorKeys(error);
        if (keys.includes('errors.token.invalid')) this.state.set('invalidLink');
        this.errors.set(keys);
      },
    });
  }
}
