import { HttpErrorResponse } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, ElementRef, computed, inject, signal, viewChild } from '@angular/core';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { TranslocoDirective } from '@jsverse/transloco';
import { PreferencesService } from '../../core/preferences.service';
import { SessionService } from '../../core/session.service';
import { AdminFailure, adminFailure } from './admin-errors';
import { AdminNotices } from './admin-notices.component';
import { AccountDetails, AdminActionName, AdminService } from './admin.service';

/** Nimmt jemandem Rechte, Zugang oder einen Anmeldeschutz. */
const dangerous: readonly AdminActionName[] = ['revoke', 'block', 'resetTwoFactor'];

const needsConfirmation: readonly AdminActionName[] = ['grant', 'revoke', 'block', 'resetTwoFactor'];

@Component({
  selector: 'app-user-detail-page',
  imports: [RouterLink, TranslocoDirective, AdminNotices],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './user-detail.page.html',
})
export class UserDetailPage {
  private readonly admin = inject(AdminService);
  private readonly sessions = inject(SessionService);
  private readonly preferences = inject(PreferencesService);
  private readonly dialog = viewChild<ElementRef<HTMLDialogElement>>('dialog');
  private readonly status = viewChild<ElementRef<HTMLElement>>('status');
  private readonly id = inject(ActivatedRoute).snapshot.paramMap.get('id') ?? '';
  protected readonly returnUrl = `/admin/users/${encodeURIComponent(this.id)}`;

  protected readonly account = signal<AccountDetails | null>(null);
  protected readonly pending = signal<AdminActionName | null>(null);
  protected readonly failure = signal<AdminFailure | null>(null);
  protected readonly done = signal(false);
  protected readonly busy = signal(false);

  /** Erklärt, warum eine naheliegende Aktion fehlt. */
  protected readonly hints = computed<string[]>(() => {
    const account = this.account();
    if (!account) return [];
    const self = account.email === this.sessions.session()?.email;
    const isAdministrator = account.roles.includes('Administrator');
    const shown: [string, boolean][] = [
      ['needsFactor', !isAdministrator && account.confirmed && !account.twoFactorEnabled && account.passkeyCount === 0],
      ['revokeFirst', isAdministrator && !self && account.twoFactorEnabled && account.passkeyCount === 0],
    ];
    return shown.filter(([, applies]) => applies).map(([name]) => name);
  });

  /** Rein für die Bedienung; die Regeln prüft der Server. */
  protected readonly actions = computed<AdminActionName[]>(() => {
    const account = this.account();
    if (!account) return [];
    const self = account.email === this.sessions.session()?.email;
    const isAdministrator = account.roles.includes('Administrator');
    const hasFactor = account.twoFactorEnabled || account.passkeyCount > 0;
    const offered: [AdminActionName, boolean][] = [
      ['grant', !isAdministrator && account.confirmed && hasFactor],
      ['revoke', isAdministrator && !self],
      ['block', !account.blockedAt && !self],
      ['unblock', !!account.blockedAt || !!account.lockedOutUntil],
      ['resetTwoFactor', account.twoFactorEnabled && !self && !(isAdministrator && account.passkeyCount === 0)],
      ['resend', !account.confirmed],
    ];
    return offered.filter(([, applies]) => applies).map(([name]) => name);
  });

  private readonly dateFormat = computed(() =>
    new Intl.DateTimeFormat(this.preferences.language() === 'de' ? 'de-DE' : 'en-US', {
      dateStyle: 'medium', timeStyle: 'short',
    }));

  constructor() {
    this.load();
  }

  protected isDangerous(action: AdminActionName): boolean {
    return dangerous.includes(action);
  }

  protected date(value: string): string {
    return this.dateFormat().format(new Date(value));
  }

  protected choose(action: AdminActionName): void {
    if (!needsConfirmation.includes(action)) {
      this.run(action);
      return;
    }
    this.pending.set(action);
    this.dialog()?.nativeElement.showModal();
  }

  protected closeDialog(): void {
    this.dialog()?.nativeElement.close();
  }

  protected confirm(): void {
    const action = this.pending();
    this.closeDialog();
    if (action) this.run(action);
  }

  private run(action: AdminActionName): void {
    this.busy.set(true);
    this.done.set(false);
    this.failure.set(null);
    this.admin.act(this.id, action).subscribe({
      // 204 liefert je nach Umgebung keinen next-Wert; complete genügt.
      complete: () => {
        this.busy.set(false);
        this.done.set(true);
        // Der benutzte Knopf verschwindet gleich; die Meldung ist das sinnvolle nächste Ziel.
        this.status()?.nativeElement.focus();
        this.load();
      },
      error: (error: HttpErrorResponse) => {
        this.busy.set(false);
        this.failure.set(adminFailure(error));
      },
    });
  }

  private load(): void {
    this.admin.details(this.id).subscribe({
      next: (account) => this.account.set(account),
      error: (error: HttpErrorResponse) => {
        this.account.set(null);
        this.failure.set(adminFailure(error));
      },
    });
  }
}
