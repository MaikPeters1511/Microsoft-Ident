import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { RouterLink, RouterOutlet } from '@angular/router';
import { TranslocoDirective } from '@jsverse/transloco';
import { PreferencesService } from './core/preferences.service';
import { LanguageSwitcherComponent } from './shell/language-switcher.component';
import { ThemeSwitcherComponent } from './shell/theme-switcher.component';

@Component({
  selector: 'app-root',
  imports: [RouterOutlet, RouterLink, TranslocoDirective, LanguageSwitcherComponent, ThemeSwitcherComponent],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './app.html',
  styleUrl: './app.scss',
})
export class App {
  constructor() {
    inject(PreferencesService); // wendet Sprache und Theme beim Start an
  }
}
