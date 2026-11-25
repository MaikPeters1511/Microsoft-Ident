import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { TranslocoDirective } from '@jsverse/transloco';
import { AppTheme, PreferencesService } from '../core/preferences.service';

@Component({
  selector: 'app-theme-switcher',
  imports: [TranslocoDirective],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <ng-container *transloco="let t">
      <label class="visually-hidden" for="theme">{{ t('shell.theme') }}</label>
      <select id="theme" class="form-control" (change)="change($event)">
        @for (option of options; track option.value) {
          <option [value]="option.value" [selected]="option.value === preferences.theme()">
            {{ t(option.key) }}
          </option>
        }
      </select>
    </ng-container>
  `,
})
export class ThemeSwitcherComponent {
  protected readonly preferences = inject(PreferencesService);
  protected readonly options = [
    { value: 'system', key: 'shell.themeSystem' },
    { value: 'light', key: 'shell.themeLight' },
    { value: 'dark', key: 'shell.themeDark' },
  ];

  protected change(event: Event): void {
    this.preferences.setTheme((event.target as HTMLSelectElement).value as AppTheme);
  }
}
