import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { Router, provideRouter } from '@angular/router';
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
    providers: [provideRouter([{ path: '', children: [] }]), provideHttpClient(), provideHttpClientTesting()],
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

  it('setzt den Fokus auf den Hauptbereich, wenn er beim Seitenwechsel verloren ginge', async () => {
    const fixture = TestBed.createComponent(App);
    document.body.appendChild(fixture.nativeElement);
    const router = TestBed.inject(Router);
    await router.navigateByUrl('/');
    await fixture.whenStable();
    (document.activeElement as HTMLElement | null)?.blur();

    await router.navigateByUrl('/?weiter');
    await fixture.whenStable();

    expect(document.activeElement?.id).toBe('main');
    document.body.replaceChildren();
  });

  it('Aktive Seite in der Navigation', async () => {
    TestBed.resetTestingModule();
    TestBed.configureTestingModule({
      imports: [TranslocoTestingModule.forRoot({
        langs: { de, en },
        translocoConfig: { availableLangs: ['de', 'en'], defaultLang: 'de' },
        preloadLangs: true,
      })],
      providers: [provideRouter([{ path: 'login', children: [] }, { path: 'register', children: [] }]),
        provideHttpClient(), provideHttpClientTesting()],
    });
    const fixture = TestBed.createComponent(App);
    await fixture.whenStable();
    TestBed.inject(HttpTestingController).expectOne('/api/auth/me').flush(null, { status: 401, statusText: 'x' });
    await TestBed.inject(Router).navigateByUrl('/register');
    await fixture.whenStable();

    const current = [...(fixture.nativeElement as HTMLElement).querySelectorAll('nav [aria-current="page"]')];
    expect(current.map((link) => link.textContent!.trim())).toEqual(['Registrieren']);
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
    expect(before).toEqual(['App', 'Einstellungen']);
    expect(after).toEqual(['App', 'Anmelden', 'Registrieren', 'Einstellungen']);
  });

  it('zeigt angemeldet Profil und Abmelden', async () => {
    const { after } = await renderWith(200, { email: 'a@example.test' });
    expect(after).toEqual(['App', 'Profil', 'Einstellungen', 'Abmelden']);
  });

  it('zeigt den Admin-Menüpunkt nur Administratoren', async () => {
    const { after } = await renderWith(200, { email: 'a@example.test', roles: ['User', 'Administrator'] });
    expect(after).toEqual(['App', 'Profil', 'Administration', 'Einstellungen', 'Abmelden']);
  });
});
