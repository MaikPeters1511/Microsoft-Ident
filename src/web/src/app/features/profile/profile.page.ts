import { ChangeDetectionStrategy, Component, computed, inject } from '@angular/core';
import { TranslocoDirective } from '@jsverse/transloco';
import { SessionService } from '../../core/session.service';
import { AccountSection } from './account.section';
import { DisplayNameSection } from './display-name.section';
import { PasskeysSection } from './passkeys.section';
import { PasswordSection } from './password.section';
import { SignOutEverywhereSection } from './sign-out-everywhere.section';
import { TwoFactorSection } from './two-factor.section';

@Component({
  selector: 'app-profile-page',
  host: { class: 'page-narrow' },
  imports: [TranslocoDirective, DisplayNameSection, PasswordSection, PasskeysSection, TwoFactorSection,
    SignOutEverywhereSection, AccountSection],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <ng-container *transloco="let t">
      @if (sessions.session(); as session) {
        <div class="profile-hero">
          <span class="avatar" aria-hidden="true">{{ initials() }}</span>
          <div class="profile-hero-text">
            <h1>{{ t('profile.title') }}</h1>
            <p>{{ t('profile.signedInAs') }} <strong>{{ session.email }}</strong></p>
            <p class="d-flex flex-wrap gap-2 align-items-center" data-test="roles">
              {{ t('profile.roles') }}
              @for (role of session.roles ?? []; track role) {
                <span class="badge">{{ t('roles.' + role) }}</span>
              }
            </p>
          </div>
        </div>
        <app-display-name-section />
        <app-password-section />
        <app-passkeys-section />
        <app-two-factor-section />
        <app-sign-out-everywhere-section />
        <app-account-section />
      }
    </ng-container>
  `,
})
export class ProfilePage {
  protected readonly sessions = inject(SessionService);

  /** Erster und letzter Teil des Anzeigenamens, sonst der erste Buchstabe der Adresse. */
  protected readonly initials = computed(() => {
    const session = this.sessions.session();
    const words = (session?.displayName ?? '').split(/\s+/).filter(Boolean);
    const sources = words.length > 1 ? [words[0], words[words.length - 1]] : words.length ? words : [session?.email ?? ''];
    // Array.from trennt nach Zeichen, nicht nach UTF-16-Einheiten.
    return sources.map((word) => (Array.from(word)[0] ?? '').toLocaleUpperCase()).join('');
  });
}
