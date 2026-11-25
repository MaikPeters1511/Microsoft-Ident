import { Injectable, inject } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { Title } from '@angular/platform-browser';
import { RouterStateSnapshot, TitleStrategy } from '@angular/router';
import { TranslocoService } from '@jsverse/transloco';
import { BehaviorSubject, of, switchMap } from 'rxjs';

/** Routen tragen Übersetzungsschlüssel als Titel; der Titel folgt auch einem Sprachwechsel. */
@Injectable({ providedIn: 'root' })
export class TranslatedTitleStrategy extends TitleStrategy {
  private readonly key = new BehaviorSubject<string | null>(null);

  constructor() {
    super();
    const title = inject(Title);
    const transloco = inject(TranslocoService);
    this.key
      .pipe(
        switchMap((key) => (key ? transloco.selectTranslate<string>(key) : of(null))),
        takeUntilDestroyed(),
      )
      .subscribe((text) => title.setTitle(text ? `${text} – App` : 'App'));
  }

  override updateTitle(snapshot: RouterStateSnapshot): void {
    this.key.next(this.buildTitle(snapshot) ?? null);
  }
}
