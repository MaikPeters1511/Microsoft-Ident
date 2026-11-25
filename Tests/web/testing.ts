import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { Type } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { TranslocoTestingModule } from '@jsverse/transloco';
import de from '../../src/web/public/i18n/de.json';
import en from '../../src/web/public/i18n/en.json';

export function setup() {
  // Eine gespeicherte Sprach- oder Theme-Wahl darf nicht in den nächsten Test durchsickern.
  globalThis.localStorage?.clear?.();
  // Die Testumgebung meldet en-US; die Erwartungen sind deutsch.
  vi.spyOn(navigator, 'language', 'get').mockReturnValue('de-DE');
  TestBed.configureTestingModule({
    imports: [TranslocoTestingModule.forRoot({
      langs: { de, en },
      translocoConfig: { availableLangs: ['de', 'en'], defaultLang: 'de' },
      preloadLangs: true,
    })],
    providers: [provideRouter([]), provideHttpClient(), provideHttpClientTesting()],
  });
}

export async function render<T>(component: Type<T>) {
  const fixture = TestBed.createComponent(component);
  document.body.appendChild(fixture.nativeElement); // nötig, damit Fokus prüfbar ist
  await fixture.whenStable();
  const element = fixture.nativeElement as HTMLElement;
  return { fixture, element, http: TestBed.inject(HttpTestingController) };
}

export async function type(fixture: ComponentFixture<unknown>, selector: string, value: string) {
  const input = (fixture.nativeElement as HTMLElement).querySelector<HTMLInputElement>(selector)!;
  input.value = value;
  input.dispatchEvent(new Event('input'));
  await fixture.whenStable();
}

export async function submit(fixture: ComponentFixture<unknown>) {
  (fixture.nativeElement as HTMLElement).querySelector('form')!
    .dispatchEvent(new Event('submit', { cancelable: true }));
  await fixture.whenStable();
}

/** Beantwortet den Antiforgery-Abruf und liefert den folgenden POST. */
export function expectPost(http: HttpTestingController, url: string) {
  http.expectOne('/api/auth/antiforgery').flush(null);
  return http.expectOne(url);
}
