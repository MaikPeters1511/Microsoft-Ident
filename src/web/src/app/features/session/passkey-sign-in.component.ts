import { ChangeDetectionStrategy, Component, DestroyRef, OnInit, inject, output, signal } from '@angular/core';
import { TranslocoDirective } from '@jsverse/transloco';
import { PasskeyService, passkeyErrorKeys } from '../../core/passkey.service';

@Component({
  selector: 'app-passkey-sign-in',
  imports: [TranslocoDirective],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <ng-container *transloco="let t">
      @if (errors().length) {
        <div class="alert theme-danger" role="alert">
          @for (key of errors(); track key) {
            <p class="mb-0">{{ t(key) }}</p>
          }
        </div>
      }
      @if (supported) {
        <p class="or-divider">{{ t('login.or') }}</p>
        <p class="mb-0">
          <button type="button" class="btn-outline theme-primary" data-test="passkey" [disabled]="busy()"
            (click)="signInWithButton()">
            {{ t('passkeys.signIn') }}
          </button>
        </p>
      }
    </ng-container>
  `,
})
export class PasskeySignInComponent implements OnInit {
  readonly signedIn = output<void>();

  private readonly passkeys = inject(PasskeyService);
  protected readonly supported = this.passkeys.isSupported();
  protected readonly busy = signal(false);
  protected readonly errors = signal<string[]>([]);
  private conditional: { controller: AbortController; done: Promise<void> } | null = null;
  private destroyed = false;

  constructor() {
    inject(DestroyRef).onDestroy(() => {
      this.destroyed = true;
      this.conditional?.controller.abort();
    });
  }

  ngOnInit(): void {
    if (this.supported) void this.startConditional();
  }

  /**
   * Beendet die Conditional UI. Das Promise erfüllt sich erst, wenn auch ein laufender Optionsabruf
   * fertig ist: Dessen Antwort würde sonst das Cookie eines offenen zweiten Faktors überschreiben.
   */
  stop(): Promise<void> | null {
    if (!this.conditional) return null;
    const { controller, done } = this.conditional;
    controller.abort();
    return done;
  }

  protected async signInWithButton(): Promise<void> {
    this.busy.set(true);
    this.errors.set([]);
    const waiting = this.stop();
    if (waiting) await waiting;
    try {
      await this.passkeys.signIn();
      this.signedIn.emit();
    } catch (error) {
      this.errors.set(passkeyErrorKeys(error));
    } finally {
      this.busy.set(false);
    }
  }

  private async startConditional(): Promise<void> {
    if (!(await this.passkeys.supportsConditional()) || this.destroyed || this.busy()) return;
    const controller = new AbortController();
    const run = async () => {
      try {
        await this.passkeys.signIn('conditional', controller.signal);
        if (!controller.signal.aborted) this.signedIn.emit();
      } catch (error) {
        // Im Hintergrund zählt nur, dass ein ausgewählter Passkey abgelehnt wurde.
        const keys = passkeyErrorKeys(error);
        if (!controller.signal.aborted && keys.includes('passkeys.rejected')) this.errors.set(keys);
      } finally {
        if (this.conditional?.controller === controller) this.conditional = null;
      }
    };
    this.conditional = { controller, done: Promise.resolve() };
    this.conditional.done = run();
  }
}
