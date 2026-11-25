import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { TranslocoDirective } from '@jsverse/transloco';
import { AccountPreferences } from '../core/account-preferences';
import { AppLanguage, PreferencesService } from '../core/preferences.service';

@Component({
  selector: 'app-language-switcher',
  imports: [TranslocoDirective],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <ng-container *transloco="let t">
      <label class="visually-hidden" for="language">{{ t('shell.language') }}</label>
      <select id="language" class="form-control" (change)="change($event)">
        @for (option of options; track option.value) {
          <!-- Sprachnamen stehen bewusst immer in ihrer eigenen Sprache. -->
          <option [value]="option.value" [lang]="option.value" [selected]="option.value === preferences.language()">
            {{ option.label }}
          </option>
        }
      </select>
    </ng-container>
  `,
})
export class LanguageSwitcherComponent {
  protected readonly preferences = inject(PreferencesService);
  private readonly account = inject(AccountPreferences);
  protected readonly options = [
    { value: 'de', label: 'Deutsch' },
    { value: 'en', label: 'English' },
  ];

  protected change(event: Event): void {
    this.account.setLanguage((event.target as HTMLSelectElement).value as AppLanguage);
  }
}
