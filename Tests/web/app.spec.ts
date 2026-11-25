import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { TranslocoTestingModule } from '@jsverse/transloco';
import { App } from '../../src/web/src/app/app';
import de from '../../src/web/public/i18n/de.json';
import en from '../../src/web/public/i18n/en.json';

describe('App', () => {
  beforeEach(() => TestBed.configureTestingModule({
    imports: [TranslocoTestingModule.forRoot({
      langs: { de, en },
      translocoConfig: { availableLangs: ['de', 'en'], defaultLang: 'de' },
      preloadLangs: true,
    })],
    providers: [provideRouter([])],
  }));

  it('zeigt Produktnamen, Hauptbereich und beschriftete Umschalter', async () => {
    const fixture = TestBed.createComponent(App);
    await fixture.whenStable();
    const element = fixture.nativeElement as HTMLElement;

    expect(element.querySelector('header .navbar-brand')?.textContent?.trim()).toBe('App');
    expect(element.querySelector('main#main')).not.toBeNull();
    for (const id of ['language', 'theme']) {
      expect(element.querySelector(`label[for="${id}"]`)).not.toBeNull();
      expect(element.querySelector(`select#${id}`)).not.toBeNull();
    }
  });
});
