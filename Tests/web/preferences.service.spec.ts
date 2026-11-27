import { TestBed } from '@angular/core/testing';
import { TranslocoService, TranslocoTestingModule } from '@jsverse/transloco';
import { PreferencesService } from '../../src/web/src/app/core/preferences.service';
import de from '../../src/web/public/i18n/de.json';
import en from '../../src/web/public/i18n/en.json';

function memoryStorage(initial: Record<string, string> = {}): Storage {
  const data = new Map(Object.entries(initial));
  return {
    get length() { return data.size; },
    clear: () => data.clear(),
    getItem: (key: string) => data.get(key) ?? null,
    key: (index: number) => [...data.keys()][index] ?? null,
    removeItem: (key: string) => { data.delete(key); },
    setItem: (key: string, value: string) => { data.set(key, value); },
  };
}

function create(): PreferencesService {
  TestBed.configureTestingModule({
    imports: [TranslocoTestingModule.forRoot({
      langs: { de, en },
      translocoConfig: { availableLangs: ['de', 'en'], defaultLang: 'de' },
    })],
  });
  return TestBed.inject(PreferencesService);
}

const browserLanguage = (value: string) => vi.spyOn(navigator, 'language', 'get').mockReturnValue(value);

describe('PreferencesService', () => {
  beforeEach(() => {
    vi.stubGlobal('localStorage', memoryStorage());
    document.documentElement.removeAttribute('data-bs-theme');
    document.documentElement.lang = '';
  });
  afterEach(() => {
    vi.unstubAllGlobals();
    vi.restoreAllMocks();
  });

  it('folgt ohne gespeicherte Wahl der Browsersprache', () => {
    browserLanguage('en-US');
    expect(create().language()).toBe('en');
  });

  it('fällt bei anderer Browsersprache auf Deutsch zurück', () => {
    browserLanguage('fr-FR');
    expect(create().language()).toBe('de');
  });

  it('bevorzugt die lokale Wahl vor der Browsersprache', () => {
    browserLanguage('en-US');
    localStorage.setItem('lang', 'de');
    expect(create().language()).toBe('de');
  });

  it('Sprache als Besucher wechseln: wirkt sofort und bleibt erhalten', () => {
    browserLanguage('de-DE');
    const service = create();

    service.setLanguage('en');

    expect(TestBed.inject(TranslocoService).getActiveLang()).toBe('en');
    expect(document.documentElement.lang).toBe('en');
    expect(localStorage.getItem('lang')).toBe('en');
  });

  it('Theme wechseln: wirkt sofort und bleibt erhalten', () => {
    const service = create();

    service.setTheme('dark');

    expect(document.documentElement.getAttribute('data-bs-theme')).toBe('dark');
    expect(localStorage.getItem('theme')).toBe('dark');
  });

  it('Systemeinstellung folgen: bei System bleibt das Attribut weg', () => {
    localStorage.setItem('theme', 'light');
    const service = create();

    service.setTheme('system');

    expect(document.documentElement.hasAttribute('data-bs-theme')).toBe(false);
    expect(service.theme()).toBe('system');
  });

  it.each([[null, 'aurora'], ['forest', 'forest'], ['neon', 'aurora'], ['Forest', 'aurora']])(
    'nimmt als gespeichertes Theme %s -> %s und setzt es am Wurzelelement', (stored, expected) => {
      if (stored) localStorage.setItem('colorTheme', stored);

      const service = create();

      expect(service.colorTheme()).toBe(expected);
      expect(document.documentElement.getAttribute('data-theme')).toBe(expected);
    });

  it('wechselt das Theme sofort, merkt es sich und lässt die Darstellung unberührt', () => {
    const service = create();
    service.setTheme('dark');

    service.setColorTheme('berry');

    expect(document.documentElement.getAttribute('data-theme')).toBe('berry');
    expect(localStorage.getItem('colorTheme')).toBe('berry');
    expect(document.documentElement.getAttribute('data-bs-theme')).toBe('dark');
  });

  it('funktioniert, wenn der Speicher gesperrt ist', () => {
    const denied = () => { throw new DOMException('denied', 'SecurityError'); };
    vi.stubGlobal('localStorage', { getItem: denied, setItem: denied });
    const service = create();

    service.setTheme('dark');
    service.setColorTheme('slate');

    expect(service.theme()).toBe('dark');
    expect(service.colorTheme()).toBe('slate');
  });
});

describe('Übersetzungen', () => {
  const keys = (value: object, prefix = ''): string[] =>
    Object.entries(value).flatMap(([key, child]) =>
      typeof child === 'object' ? keys(child as object, `${prefix}${key}.`) : [`${prefix}${key}`]);

  it('haben in DE und EN dieselben Schlüssel', () => {
    expect(keys(en).sort()).toEqual(keys(de).sort());
  });
});
