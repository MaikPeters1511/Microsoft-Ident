import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { Router, RouterLink, RouterOutlet } from '@angular/router';
import { TranslocoDirective } from '@jsverse/transloco';
import { PreferencesService } from './core/preferences.service';
import { SessionService } from './core/session.service';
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
  protected readonly sessions = inject(SessionService);
  private readonly router = inject(Router);

  constructor() {
    inject(PreferencesService); // wendet Sprache und Theme beim Start an
    this.sessions.load().subscribe();
  }

  protected signOut(): void {
    this.sessions.signOut().subscribe({
      next: () => void this.router.navigate(['/login']),
      // Bei einem Fehler bleibt die Sitzung sichtbar bestehen; 401 behandelt der Interceptor.
      error: () => this.sessions.load().subscribe(),
    });
  }
}
