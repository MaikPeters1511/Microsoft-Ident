import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { TranslocoDirective } from '@jsverse/transloco';
import { AccountPreferences } from '../../core/account-preferences';
import { colorThemes } from '../../core/color-themes';
import { AppTheme, PreferencesService } from '../../core/preferences.service';

@Component({
  selector: 'app-settings-page',
  imports: [TranslocoDirective],
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { class: 'settings-page' },
  templateUrl: './settings.page.html',
})
export class SettingsPage {
  protected readonly preferences = inject(PreferencesService);
  protected readonly account = inject(AccountPreferences);
  protected readonly colorThemes = colorThemes;
  protected readonly appearances: readonly { value: AppTheme; key: string }[] = [
    { value: 'system', key: 'shell.themeSystem' },
    { value: 'light', key: 'shell.themeLight' },
    { value: 'dark', key: 'shell.themeDark' },
  ];
}
