import { TestBed } from '@angular/core/testing';
import { routes } from '../../src/web/src/app/app.routes';
import { AuroraBackgroundComponent } from '../../src/web/src/app/shared/aurora/aurora-background.component';
import { AURORA_COLORS, AURORA_RENDERER, AuroraColors, parseColor } from '../../src/web/src/app/shared/aurora/aurora-renderer';
import { render, setup } from './testing';

const color = { r: 0.1, g: 0.2, b: 0.3, a: 0.5 };
const colors: AuroraColors = [color, color, color];

describe('Nordlicht-Hintergrund', () => {
  let created: number;
  let drawn: number;
  let disposed: number;
  let lose: () => void;

  beforeEach(() => {
    setup();
    created = 0;
    drawn = 0;
    disposed = 0;
  });
  afterEach(() => document.body.replaceChildren());

  function provide(options: { graphics?: boolean; colors?: AuroraColors | null } = {}) {
    TestBed.overrideProvider(AURORA_RENDERER, {
      useValue: (_: HTMLCanvasElement, onLost: () => void) => {
        lose = onLost;
        created++;
        return options.graphics === false ? null : { draw: () => drawn++, dispose: () => disposed++ };
      },
    });
    TestBed.overrideProvider(AURORA_COLORS, { useValue: () => (options.colors === undefined ? colors : options.colors) });
  }

  it('ist Schmuck, den Hilfstechnik nicht sieht, und zeigt seinen Zustand', async () => {
    provide();
    const { element } = await render(AuroraBackgroundComponent);

    expect(element.getAttribute('aria-hidden')).toBe('true');
    expect(element.querySelector('canvas')).not.toBeNull();
    expect(element.querySelector('button, a, input, [tabindex]')).toBeNull();
    expect(['moving', 'still']).toContain(element.getAttribute('data-state'));
    expect(drawn).toBeGreaterThan(0);
  });

  it('meldet fehlende Grafikunterstützung', async () => {
    provide({ graphics: false });
    const { element } = await render(AuroraBackgroundComponent);

    expect(element.getAttribute('data-state')).toBe('unavailable');
    expect(element.hasAttribute('data-lost')).toBe(false);
  });

  it('baut in einem Theme ohne Effekt keine Grafik auf', async () => {
    provide({ colors: null });
    const { element } = await render(AuroraBackgroundComponent);

    expect(element.getAttribute('data-state')).toBe('off');
    expect(created).toBe(0);
    expect(drawn).toBe(0);
  });

  it('gibt nach Verlust der Grafikverbindung den Platz frei', async () => {
    provide();
    const { fixture, element } = await render(AuroraBackgroundComponent);

    lose();
    await fixture.whenStable();

    expect(element.getAttribute('data-state')).toBe('unavailable');
    expect(element.hasAttribute('data-lost')).toBe(true);
    expect(disposed).toBe(1);
  });

  it('gibt beim Verlassen die Grafik frei', async () => {
    provide();
    const { fixture } = await render(AuroraBackgroundComponent);

    fixture.destroy();

    expect(disposed).toBe(1);
  });

  it('erscheint nur auf Anmelden und Registrieren', () => {
    expect(routes.filter((r) => r.data?.['aurora'] === true).map((r) => r.path).sort()).toEqual(['login', 'register']);
  });

  it('liest Farben in der Schreibweise des Browsers', () => {
    expect(parseColor('rgb(255, 0, 51)')).toEqual({ r: 1, g: 0, b: 0.2, a: 1 });
    expect(parseColor('rgba(0, 255, 0, 0.5)')).toEqual({ r: 0, g: 1, b: 0, a: 0.5 });
    expect(parseColor('')).toBeNull();
    expect(parseColor('oklch(0.7 0.1 200)')).toBeNull();
  });
});
