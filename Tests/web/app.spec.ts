import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { TranslocoTestingModule } from '@jsverse/transloco';
import { App } from '../../src/web/src/app/app';
import de from '../../src/web/public/i18n/de.json';
import en from '../../src/web/public/i18n/en.json';

describe('App', () => {
  beforeEach(() => vi.spyOn(navigator, 'language', 'get').mockReturnValue('de-DE'));
  afterEach(() => vi.restoreAllMocks());

  beforeEach(() => TestBed.configureTestingModule({
    imports: [TranslocoTestingModule.forRoot({
      langs: { de, en },
      translocoConfig: { availableLangs: ['de', 'en'], defaultLang: 'de' },
      preloadLangs: true,
    })],
    providers: [provideRouter([]), provideHttpClient(), provideHttpClientTesting()],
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

  async function renderWith(status: number, body: unknown) {
    const fixture = TestBed.createComponent(App);
    await fixture.whenStable();
    const element = fixture.nativeElement as HTMLElement;
    const links = () => [...element.querySelectorAll('nav a, nav button')].map((e) => e.textContent!.trim());
    const before = links();
    TestBed.inject(HttpTestingController).expectOne('/api/auth/me').flush(body as object, { status, statusText: 'x' });
    await fixture.whenStable();
    return { before, after: links() };
  }

  it('zeigt anonym Anmelden und Registrieren, bei unbekanntem Zustand keines', async () => {
    const { before, after } = await renderWith(401, null);
    expect(before).toEqual(['App']);
    expect(after).toEqual(['App', 'Anmelden', 'Registrieren']);
  });

  it('zeigt angemeldet Profil und Abmelden', async () => {
    const { after } = await renderWith(200, { email: 'a@example.test' });
    expect(after).toEqual(['App', 'Profil', 'Abmelden']);
  });

  it('zeigt den Admin-Menüpunkt nur Administratoren', async () => {
    const { after } = await renderWith(200, { email: 'a@example.test', roles: ['User', 'Administrator'] });
    expect(after).toEqual(['App', 'Profil', 'Administration', 'Abmelden']);
  });
});
