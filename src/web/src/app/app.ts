import { ChangeDetectionStrategy, Component, DOCUMENT, Injector, afterNextRender, inject } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { NavigationEnd, Router, RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { TranslocoDirective } from '@jsverse/transloco';
import { filter, skip } from 'rxjs';
import { AccountPreferences } from './core/account-preferences';
import { SessionService } from './core/session.service';
import { LanguageSwitcherComponent } from './shell/language-switcher.component';
import { ThemeSwitcherComponent } from './shell/theme-switcher.component';

@Component({
  selector: 'app-root',
  imports: [RouterOutlet, RouterLink, RouterLinkActive, TranslocoDirective, LanguageSwitcherComponent, ThemeSwitcherComponent],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './app.html',
  styleUrl: './app.scss',
})
export class App {
  protected readonly sessions = inject(SessionService);
  private readonly router = inject(Router);

  constructor() {
    inject(AccountPreferences); // wendet Sprache und Theme an, mit Vorrang für das Konto
    this.sessions.load().subscribe();

    const document = inject(DOCUMENT);
    const injector = inject(Injector);
    // Nach einem Seitenwechsel nur eingreifen, wenn der Fokus sonst am Seitenanfang landete.
    this.router.events
      .pipe(filter((event) => event instanceof NavigationEnd), skip(1), takeUntilDestroyed())
      .subscribe(() => afterNextRender(() => {
        if (document.activeElement === document.body) document.getElementById('main')?.focus();
      }, { injector }));
  }

  protected signOut(): void {
    this.sessions.signOut().subscribe({
      next: () => void this.router.navigate(['/login']),
      // Bei einem Fehler bleibt die Sitzung sichtbar bestehen; 401 behandelt der Interceptor.
      error: () => this.sessions.load().subscribe(),
    });
  }
}
