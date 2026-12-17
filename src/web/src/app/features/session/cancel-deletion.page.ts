import { HttpErrorResponse } from '@angular/common/http';
import {
  ChangeDetectionStrategy, Component, ElementRef, Injector, OnInit, afterNextRender, inject, signal, viewChild,
} from '@angular/core';
import { NonNullableFormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { TranslocoDirective } from '@jsverse/transloco';
import { AuthApi } from '../../core/auth-api';
import { errorKeys } from '../../core/error-keys';
import { FocusInvalidDirective } from '../../core/focus-invalid.directive';

@Component({
  selector: 'app-cancel-deletion-page',
  imports: [FocusInvalidDirective, ReactiveFormsModule, RouterLink, TranslocoDirective],
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { class: 'panel auth-page' },
  template: `
    <ng-container *transloco="let t">
      <h1 #heading tabindex="-1">{{ t('cancelDeletion.title') }}</h1>

      @if (errors().length) {
        <div class="alert theme-danger" role="alert">
          @for (key of errors(); track key) {
            <p class="mb-0">{{ t(key) }}</p>
          }
        </div>
      }
      <div role="status">
        @if (cancelled()) {
          <p>{{ t('cancelDeletion.success') }}</p>
        }
      </div>

      @if (cancelled()) {
        <p><a routerLink="/login">{{ t('login.title') }}</a></p>
      } @else {
        <p>{{ t('cancelDeletion.explanation') }}</p>
        <form appFocusInvalid [formGroup]="form" (ngSubmit)="cancel()" novalidate>
          <div class="mb-3">
            <label class="form-label" for="password">{{ t('register.password') }}</label>
            <input id="password" type="password" class="form-control" formControlName="password"
              autocomplete="current-password" [attr.aria-invalid]="invalid()"
              [attr.aria-describedby]="invalid() ? 'password-error' : null" />
            @if (invalid()) {
              <p id="password-error" class="fg-danger">{{ t('errors.password.required') }}</p>
            }
          </div>
          <button type="submit" class="btn-solid theme-primary" [disabled]="busy()">{{ t('cancelDeletion.submit') }}</button>
        </form>
        <p class="mt-3"><a routerLink="/forgot-password">{{ t('login.forgot') }}</a></p>
      }
    </ng-container>
  `,
})
export class CancelDeletionPage implements OnInit {
  private readonly api = inject(AuthApi);
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  private readonly injector = inject(Injector);
  private readonly heading = viewChild.required<ElementRef<HTMLElement>>('heading');
  private accountId = '';
  private token = '';

  protected readonly form = inject(NonNullableFormBuilder).group({
    password: ['', [Validators.required, Validators.maxLength(128)]],
  });
  protected readonly submitted = signal(false);
  protected readonly busy = signal(false);
  protected readonly cancelled = signal(false);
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

  // Bewusst erst auf Knopfdruck mit Passwort: Das Öffnen des Links darf nichts widerrufen.
  protected cancel(): void {
    this.submitted.set(true);
    if (this.form.invalid) return;
    this.busy.set(true);
    this.errors.set([]);
    this.api.post('/api/account/deletion/cancel', {
      accountId: this.accountId, token: this.token, password: this.form.getRawValue().password,
    }).subscribe({
      next: () => {
        this.busy.set(false);
        this.cancelled.set(true);
        afterNextRender(() => this.heading().nativeElement.focus(), { injector: this.injector });
      },
      error: (error: HttpErrorResponse) => {
        this.busy.set(false);
        this.submitted.set(false);
        this.form.reset();
        this.errors.set(errorKeys(error));
      },
    });
  }
}
