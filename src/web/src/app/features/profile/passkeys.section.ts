import { HttpClient, HttpErrorResponse } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, ElementRef, computed, inject, signal, viewChild } from '@angular/core';
import { NonNullableFormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { TranslocoDirective } from '@jsverse/transloco';
import { firstValueFrom } from 'rxjs';
import { AuthApi } from '../../core/auth-api';
import { PasskeyService, passkeyErrorKeys } from '../../core/passkey.service';
import { PreferencesService } from '../../core/preferences.service';
import { ReauthenticationNotice, needsReauthentication } from './reauthentication-notice.component';
import { FocusInvalidDirective } from '../../core/focus-invalid.directive';

interface Passkey {
  id: string;
  name: string;
  createdAt: string;
}

@Component({
  selector: 'app-passkeys-section',
  imports: [FocusInvalidDirective, ReactiveFormsModule, TranslocoDirective, ReauthenticationNotice],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './passkeys.section.html',
})
export class PasskeysSection {
  private readonly http = inject(HttpClient);
  private readonly api = inject(AuthApi);
  private readonly passkeys = inject(PasskeyService);
  private readonly preferences = inject(PreferencesService);
  private readonly dialog = viewChild<ElementRef<HTMLDialogElement>>('dialog');

  protected readonly supported = this.passkeys.isSupported();
  protected readonly items = signal<Passkey[] | null>(null);
  protected readonly editing = signal<string | null>(null);
  protected readonly deleting = signal<Passkey | null>(null);
  protected readonly busy = signal(false);
  protected readonly reauthentication = signal(false);
  protected readonly errors = signal<string[]>([]);
  private readonly dateFormat = computed(() =>
    new Intl.DateTimeFormat(this.preferences.language() === 'de' ? 'de-DE' : 'en-US', {
      day: '2-digit', month: '2-digit', year: 'numeric',
    }));

  protected readonly form = inject(NonNullableFormBuilder).group({
    name: ['', [Validators.required, Validators.pattern(/.*\S.*/), Validators.maxLength(50)]],
  });
  protected readonly submitted = signal(false);

  constructor() {
    this.load();
  }

  protected date(value: string): string {
    return this.dateFormat().format(new Date(value));
  }

  protected add(): Promise<void> {
    return this.run(() => this.passkeys.register());
  }

  protected edit(passkey: Passkey): void {
    this.submitted.set(false);
    this.form.setValue({ name: passkey.name });
    this.editing.set(passkey.id);
  }

  protected rename(id: string): void {
    this.submitted.set(true);
    if (this.form.invalid) return;
    const name = this.form.getRawValue().name.trim();
    void this.run(async () => {
      await firstValueFrom(this.api.put(this.url(id), { name }), { defaultValue: undefined });
      this.editing.set(null);
    });
  }

  protected askToDelete(passkey: Passkey): void {
    this.deleting.set(passkey);
    this.dialog()?.nativeElement.showModal();
  }

  protected closeDialog(): void {
    this.dialog()?.nativeElement.close();
  }

  protected confirmDelete(): void {
    const passkey = this.deleting();
    this.closeDialog();
    if (!passkey) return;
    void this.run(() => firstValueFrom(this.api.delete(this.url(passkey.id)), { defaultValue: undefined }));
  }

  private url(id: string): string {
    return `/api/auth/passkeys/${encodeURIComponent(id)}`;
  }

  private load(): void {
    this.http.get<Passkey[]>('/api/auth/passkeys').subscribe({
      next: (items) => this.items.set(items),
      error: (error: HttpErrorResponse) => this.errors.set(passkeyErrorKeys(error)),
    });
  }

  private async run(action: () => Promise<unknown>): Promise<void> {
    this.busy.set(true);
    this.errors.set([]);
    this.reauthentication.set(false);
    try {
      await action();
      this.load();
    } catch (error) {
      if (needsReauthentication(error as HttpErrorResponse)) this.reauthentication.set(true);
      else this.errors.set(passkeyErrorKeys(error));
    } finally {
      this.busy.set(false);
    }
  }
}
