# Nordlicht-Effekt beim Anmelden und Registrieren – Implementierungsplan (Stufe 14)

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Hinter der Karte auf Anmelden und Registrieren weht höchstens 5 Sekunden lang ein Nordlicht und bleibt dann als Standbild stehen.

**Architecture:** Drei getrennte Teile: `AuroraMotion` (Zeitsteuerung ohne Grafik), `aurora-renderer.ts` (WebGL und Farben) und `AuroraBackgroundComponent` (verbindet beide, zeigt den Zustand). Die Komponente sitzt in der App-Hülle, wird nur auf Routen mit `data: { aurora: true }` angezeigt und mit `@defer` nachgeladen. Sie liegt **nicht** in der Anmeldekarte: Deren Einblend-Animation (`transform`) würde ein `position: fixed` einfangen und den Effekt über den Kartenhintergrund legen.

**Tech Stack:** Angular 22, WebGL 1 ohne Bibliothek. **Keine neuen Pakete, keine Downloads, keine Migration.**

**Spec:** `UserStories/sign-in-aurora-effect.openspec.md` (nach der Abnahme am 2026-11-27: `UserStories/archive/2026-11-27-sign-in-aurora-effect.openspec.md`, Requirements in `UserStories/specs/sign-in-appearance.openspec.md`).

## Global Constraints
- Branch `feature/account-authentication`; nicht pushen, nicht mergen. Conventional Commits mit `Co-Authored-By: Claude Sonnet 5.5 <noreply@anthropic.com>`. Commit nur nach grünem Lauf (`&&`).
- Test vor Implementierung, jeden neuen Test zuerst rot sehen. Alle Tests in `Tests/`.
- Kein Code von shaders.com, keine Anfragen an fremde Server.
- Bewegung endet nach höchstens 5000 ms (gewählt: 4500 ms). Effekt nur in `aurora`, `sunset`, `berry`.
- Zustände am Element `app-aurora-background`, Attribut `data-state`: `moving`, `still`, `off` (Theme ohne Effekt), `unavailable`; nach Verlust der Grafikverbindung zusätzlich `data-lost`.
- Startbundle unter 500 kB.
- Der Abdeckungstest (`SpecCoverageTests`) ist seit der neuen Spec rot und wird erst in Task 3 grün; bis dahin gibt es keinen Commit.
- Das Volume `app-postgres-data` enthält ein echtes lokales Konto: **nicht löschen**. Vor Testläufen `aspire stop --non-interactive`.

---

### Task 1: Zeitsteuerung

**Files:** Create: `src/web/src/app/shared/aurora/aurora-motion.ts`, `Tests/web/aurora-motion.spec.ts`

**Interfaces – Produces:**
```ts
export const settleDurationMs = 4500;
export const settledTime = 6;
export function timeAt(elapsedMs: number): number;
export interface FrameClock { now(): number; request(callback: () => void): number; cancel(id: number): void; }
export class AuroraMotion {
  constructor(clock: FrameClock, draw: (time: number) => void);
  readonly settled: boolean; // Getter
  start(reducedMotion: boolean): void;
  redraw(): void;   // ein Bild neu zeichnen, ohne die Bewegung neu zu starten
  settle(): void;   // sofort zum Standbild
  destroy(): void;
}
```

- [x] **Step 1: Rote Tests** `Tests/web/aurora-motion.spec.ts`:
```ts
import { AuroraMotion, FrameClock, settleDurationMs, settledTime, timeAt } from '../../src/web/src/app/shared/aurora/aurora-motion';

class FakeClock implements FrameClock {
  time = 1000;
  private next = 1;
  readonly waiting = new Map<number, () => void>();
  now() { return this.time; }
  request(callback: () => void) { this.waiting.set(this.next, callback); return this.next++; }
  cancel(id: number) { this.waiting.delete(id); }
  /** Lässt Zeit vergehen und führt die anstehenden Bilder aus. */
  advance(ms: number) {
    this.time += ms;
    const callbacks = [...this.waiting.values()];
    this.waiting.clear();
    callbacks.forEach((callback) => callback());
  }
}

describe('Bewegung des Nordlichts', () => {
  let clock: FakeClock;
  let frames: number[];
  let motion: AuroraMotion;
  beforeEach(() => {
    clock = new FakeClock();
    frames = [];
    motion = new AuroraMotion(clock, (time) => frames.push(time));
  });

  it('dauert höchstens 5 Sekunden', () => expect(settleDurationMs).toBeLessThanOrEqual(5000));

  it('bremst gleichmäßig bis zum Stillstand ab', () => {
    const steps = [0, 1, 2, 3, 4, 5].map((n) => timeAt((settleDurationMs / 5) * n));
    const speeds = steps.slice(1).map((value, i) => value - steps[i]);
    expect(steps[0]).toBe(0);
    expect(steps[5]).toBe(settledTime);
    expect(speeds.every((speed, i) => speed > 0 && (i === 0 || speed < speeds[i - 1]))).toBe(true);
    expect(timeAt(settleDurationMs * 3)).toBe(settledTime);
  });

  it('zeichnet bis zum Ende und fordert danach kein Bild mehr an', () => {
    motion.start(false);
    clock.advance(100);
    expect(motion.settled).toBe(false);

    clock.advance(settleDurationMs);

    expect(motion.settled).toBe(true);
    expect(frames.at(-1)).toBe(settledTime);
    expect(clock.waiting.size).toBe(0);
  });

  it('zeigt bei reduzierter Bewegung genau ein Standbild', () => {
    motion.start(true);

    expect(frames).toEqual([settledTime]);
    expect(motion.settled).toBe(true);
    expect(clock.waiting.size).toBe(0);
  });

  it('kommt sofort zur Ruhe, wenn Bewegung währenddessen abgestellt wird', () => {
    motion.start(false);
    clock.advance(100);

    motion.settle();

    expect(motion.settled).toBe(true);
    expect(frames.at(-1)).toBe(settledTime);
    expect(clock.waiting.size).toBe(0);
  });

  it('zeichnet nach dem Ende neu, ohne die Bewegung neu zu starten', () => {
    motion.start(true);

    motion.redraw();

    expect(frames).toEqual([settledTime, settledTime]);
    expect(clock.waiting.size).toBe(0);
  });

  it('startet beim Neuzeichnen während der Bewegung keine zweite Schleife', () => {
    motion.start(false);
    clock.advance(1000);

    motion.redraw();

    expect(frames.at(-1)).toBe(timeAt(1000));
    expect(clock.waiting.size).toBe(1);
  });

  it('zeichnet nach dem Beenden nicht mehr', () => {
    motion.start(false);
    const count = frames.length;

    motion.destroy();
    motion.redraw();
    motion.settle();
    clock.advance(100);

    expect(frames.length).toBe(count);
    expect(clock.waiting.size).toBe(0);
  });
});
```
- [x] **Step 2:** `npm run test:web` → rot (Modul fehlt).
- [x] **Step 3: Implementierung** `aurora-motion.ts`:
```ts
/** Bewegung endet unter der Grenze von 5 Sekunden (WCAG 2.2.2), mit etwas Abstand. */
export const settleDurationMs = 4500;
/** Zeitwert des Shaders im Standbild. */
export const settledTime = 6;

/** Schnell beginnen, sanft auslaufen. */
export function timeAt(elapsedMs: number): number {
  const rest = 1 - Math.min(Math.max(elapsedMs / settleDurationMs, 0), 1);
  return settledTime * (1 - rest ** 3);
}

export interface FrameClock {
  now(): number;
  request(callback: () => void): number;
  cancel(id: number): void;
}

/** Zeitsteuerung ohne Grafik. Die Zeit läuft nach der Uhr, auch wenn ein verdeckter Tab keine Bilder anfordert. */
export class AuroraMotion {
  private startedAt = 0;
  private frame: number | null = null;
  private done = false;
  private destroyed = false;

  constructor(private readonly clock: FrameClock, private readonly draw: (time: number) => void) {}

  get settled(): boolean {
    return this.done;
  }

  start(reducedMotion: boolean): void {
    this.startedAt = this.clock.now();
    if (reducedMotion) this.settle();
    else this.tick();
  }

  redraw(): void {
    if (this.destroyed) return;
    this.draw(this.done ? settledTime : timeAt(this.clock.now() - this.startedAt));
  }

  settle(): void {
    if (this.destroyed) return;
    this.cancel();
    this.done = true;
    this.draw(settledTime);
  }

  destroy(): void {
    this.destroyed = true;
    this.cancel();
  }

  private tick(): void {
    this.frame = null;
    const elapsed = this.clock.now() - this.startedAt;
    if (elapsed >= settleDurationMs) return this.settle();
    this.draw(timeAt(elapsed));
    // Das Zeichnen kann die Bewegung beendet haben (keine Grafik).
    if (!this.destroyed) this.frame = this.clock.request(() => this.tick());
  }

  private cancel(): void {
    if (this.frame !== null) this.clock.cancel(this.frame);
    this.frame = null;
  }
}
```
- [x] **Step 4:** `npm run test:web` → grün.

### Task 2: Zeichnen, Komponente und Einbau

**Files:** Create: `src/web/src/app/shared/aurora/{aurora-renderer.ts,aurora-background.component.ts}`, `Tests/web/aurora-background.spec.ts`; Modify: `src/web/src/{_themes.scss,styles.scss}`, `src/web/src/app/{app.ts,app.html,app.routes.ts}`, `Tests/Domain.Tests/Repository/ThemeStyleTests.cs`

**Interfaces – Consumes:** `AuroraMotion`, `FrameClock`. **Produces:**
```ts
export interface AuroraColor { r: number; g: number; b: number; a: number }        // alle 0..1
export type AuroraColors = readonly [AuroraColor, AuroraColor, AuroraColor];
export interface AuroraRenderer { draw(time: number, colors: AuroraColors): void; dispose(): void }
export const AURORA_RENDERER: InjectionToken<(canvas: HTMLCanvasElement, onLost: () => void) => AuroraRenderer | null>;
export const AURORA_COLORS: InjectionToken<(canvas: HTMLCanvasElement) => AuroraColors | null>;
export function parseColor(css: string): AuroraColor | null;
export class AuroraBackgroundComponent   // Selektor app-aurora-background
```

- [x] **Step 1: Rote Tests.** `Tests/web/aurora-background.spec.ts` (jsdom hat kein WebGL, deshalb Ersatz über die beiden Tokens):
```ts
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
```
Dazu in `ThemeStyleTests.cs`:
```csharp
    [Test]
    public async Task NorthernLights_ExistExactlyForTheLivelyThemes()
    {
        string[] lively = ["aurora", "sunset", "berry"];
        var findings = Codes().Where(code =>
        {
            var block = Block(code);
            var expected = lively.Contains(code);
            return block.Contains("@include lights(", StringComparison.Ordinal) != expected
                || block.Contains("@include no-lights;", StringComparison.Ordinal) == expected;
        }).ToList();

        await Assert.That(string.Join(" | ", findings)).IsEqualTo("");
    }
```
- [x] **Step 2:** `npm run test:web` und `dotnet test --project Tests/Domain.Tests -- --treenode-filter "/*/*/ThemeStyleTests/*"` → rot.
- [x] **Step 3: Farben je Theme** in `_themes.scss`. Zwei Mixins vor `:root`:
```scss
// Farben des Nordlichts auf Anmelden und Registrieren. Nur rgb()-Werte: So liefert der Browser sie lesbar zurück.
@mixin lights($first, $second, $third) {
  --aurora-1: #{$first};
  --aurora-2: #{$second};
  --aurora-3: #{$third};
}

// Ausdrücklich leeren: Die Werte aus :root würden sonst auch in ruhigen Themes gelten.
@mixin no-lights {
  --aurora-1: initial;
  --aurora-2: initial;
  --aurora-3: initial;
}
```
In `:root, [data-theme="aurora"]`:
```scss
  @include lights(
    light-dark(rgb(99 102 241 / 55%), rgb(99 102 241 / 85%)),
    light-dark(rgb(6 182 212 / 50%), rgb(34 211 238 / 70%)),
    light-dark(rgb(16 185 129 / 48%), rgb(52 211 153 / 78%))
  );
```
In `sunset`:
```scss
  @include lights(
    light-dark(rgb(249 115 22 / 52%), rgb(234 88 12 / 82%)),
    light-dark(rgb(244 63 94 / 45%), rgb(244 63 94 / 72%)),
    light-dark(rgb(234 179 8 / 48%), rgb(250 204 21 / 62%))
  );
```
In `berry`:
```scss
  @include lights(
    light-dark(rgb(168 85 247 / 50%), rgb(147 51 234 / 85%)),
    light-dark(rgb(217 70 239 / 45%), rgb(232 121 249 / 70%)),
    light-dark(rgb(236 72 153 / 42%), rgb(244 114 182 / 70%))
  );
```
In `slate`, `forest`, `contrast` je `@include no-lights;`.
- [x] **Step 4: Renderer** `aurora-renderer.ts`:
```ts
import { InjectionToken } from '@angular/core';

export interface AuroraColor { r: number; g: number; b: number; a: number }
export type AuroraColors = readonly [AuroraColor, AuroraColor, AuroraColor];

export interface AuroraRenderer {
  draw(time: number, colors: AuroraColors): void;
  dispose(): void;
}

const vertexSource = `
attribute vec2 position;
void main() { gl_Position = vec4(position, 0.0, 1.0); }
`;

// Drei Lichtbänder: wellige Unterkante, nach oben lang auslaufend, mit senkrechten Strahlen.
const fragmentSource = `
precision mediump float;
uniform vec2 resolution;
uniform float time;
uniform vec4 colors[3];

float hash(vec2 p) { return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453); }

float noise(vec2 p) {
  vec2 i = floor(p);
  vec2 f = fract(p);
  vec2 u = f * f * (3.0 - 2.0 * f);
  return mix(mix(hash(i), hash(i + vec2(1.0, 0.0)), u.x),
             mix(hash(i + vec2(0.0, 1.0)), hash(i + vec2(1.0, 1.0)), u.x), u.y);
}

vec4 band(vec2 uv, float aspect, float n, vec4 tint) {
  float x = uv.x * aspect;
  float drift = noise(vec2(x * 1.3 + n * 7.3, time * 0.22 + n));
  float center = 0.30 + 0.19 * n + 0.24 * (drift - 0.5) + 0.05 * sin(x * 3.1 + time * 0.5 + n * 2.0);
  float distance = uv.y - center;
  float falloff = distance > 0.0 ? exp(-distance * 4.2) : exp(-distance * distance * 180.0);
  float warp = noise(vec2(x * 2.2 - time * 0.18, n * 3.0));
  float rays = 0.55 + 0.45 * noise(vec2(x * 17.0 + warp * 6.0, time * 0.35 + n * 11.0));
  float light = falloff * rays * tint.a;
  return vec4(tint.rgb * light, light);
}

void main() {
  vec2 uv = gl_FragCoord.xy / resolution;
  float aspect = resolution.x / resolution.y;
  vec4 sum = band(uv, aspect, 0.0, colors[0]) + band(uv, aspect, 1.0, colors[1]) + band(uv, aspect, 2.0, colors[2]);
  float alpha = clamp(sum.a, 0.0, 0.92);
  // Vorab mit der Deckung multipliziert, wie es die Zeichenfläche erwartet; ein Hauch Rauschen gegen Farbstufen.
  vec3 color = sum.a > 0.0 ? sum.rgb / sum.a : vec3(0.0);
  alpha = clamp(alpha + (hash(gl_FragCoord.xy) - 0.5) / 160.0, 0.0, 1.0);
  gl_FragColor = vec4(color * alpha, alpha);
}
`;

function compile(gl: WebGLRenderingContext, type: number, source: string): WebGLShader | null {
  const shader = gl.createShader(type);
  if (!shader) return null;
  gl.shaderSource(shader, source);
  gl.compileShader(shader);
  return gl.getShaderParameter(shader, gl.COMPILE_STATUS) ? shader : null;
}

/** null, wenn der Browser den Effekt nicht darstellen kann. */
export function createWebGlRenderer(canvas: HTMLCanvasElement, onLost: () => void): AuroraRenderer | null {
  const gl = canvas.getContext('webgl', { alpha: true, antialias: false, powerPreference: 'low-power' });
  if (!gl) return null;
  const vertex = compile(gl, gl.VERTEX_SHADER, vertexSource);
  const fragment = compile(gl, gl.FRAGMENT_SHADER, fragmentSource);
  const program = gl.createProgram();
  if (!vertex || !fragment || !program) return null;
  gl.attachShader(program, vertex);
  gl.attachShader(program, fragment);
  gl.linkProgram(program);
  if (!gl.getProgramParameter(program, gl.LINK_STATUS)) return null;
  gl.useProgram(program);

  // Ein Dreieck, das die ganze Fläche bedeckt.
  const buffer = gl.createBuffer();
  gl.bindBuffer(gl.ARRAY_BUFFER, buffer);
  gl.bufferData(gl.ARRAY_BUFFER, new Float32Array([-1, -1, 3, -1, -1, 3]), gl.STATIC_DRAW);
  const position = gl.getAttribLocation(program, 'position');
  gl.enableVertexAttribArray(position);
  gl.vertexAttribPointer(position, 2, gl.FLOAT, false, 0, 0);

  const resolution = gl.getUniformLocation(program, 'resolution');
  const time = gl.getUniformLocation(program, 'time');
  const tints = gl.getUniformLocation(program, 'colors[0]');
  canvas.addEventListener('webglcontextlost', onLost);

  return {
    draw(value, colors) {
      // Mehr als das 1,5-Fache sieht man bei weichem Licht nicht, kostet aber Leistung.
      const scale = Math.min(canvas.ownerDocument.defaultView?.devicePixelRatio ?? 1, 1.5);
      const width = Math.max(1, Math.round(canvas.clientWidth * scale));
      const height = Math.max(1, Math.round(canvas.clientHeight * scale));
      if (canvas.width !== width || canvas.height !== height) {
        canvas.width = width;
        canvas.height = height;
      }
      gl.viewport(0, 0, width, height);
      gl.uniform2f(resolution, width, height);
      gl.uniform1f(time, value);
      gl.uniform4fv(tints, colors.flatMap((c) => [c.r, c.g, c.b, c.a]));
      gl.drawArrays(gl.TRIANGLES, 0, 3);
    },
    dispose() {
      // Zuerst abmelden: Das eigene Freigeben ist kein Verlust.
      canvas.removeEventListener('webglcontextlost', onLost);
      gl.deleteBuffer(buffer);
      gl.deleteProgram(program);
      gl.deleteShader(vertex);
      gl.deleteShader(fragment);
      gl.getExtension('WEBGL_lose_context')?.loseContext();
    },
  };
}

export function parseColor(css: string): AuroraColor | null {
  const match = /^rgba?\(\s*([\d.]+)[,\s]+([\d.]+)[,\s]+([\d.]+)(?:\s*[,/]\s*([\d.]+))?\s*\)$/.exec(css.trim());
  if (!match) return null;
  const [r, g, b] = match.slice(1, 4).map((value) => Number(value) / 255);
  return { r, g, b, a: match[4] === undefined ? 1 : Number(match[4]) };
}

/** Farben des aktiven Themes; null in einem Theme ohne Effekt. */
export function readAuroraColors(canvas: HTMLCanvasElement): AuroraColors | null {
  const view = canvas.ownerDocument.defaultView;
  if (!view) return null;
  const root = view.getComputedStyle(canvas.ownerDocument.documentElement);
  const colors: AuroraColor[] = [];
  for (const n of [1, 2, 3]) {
    if (!root.getPropertyValue(`--aurora-${n}`).trim()) return null;
    // Über eine echte Eigenschaft löst der Browser light-dark() auf.
    canvas.style.color = `var(--aurora-${n})`;
    const color = parseColor(view.getComputedStyle(canvas).color);
    if (!color) return null;
    colors.push(color);
  }
  return colors as unknown as AuroraColors;
}

export const AURORA_RENDERER = new InjectionToken('aurora-renderer', {
  providedIn: 'root',
  factory: () => createWebGlRenderer,
});

export const AURORA_COLORS = new InjectionToken('aurora-colors', {
  providedIn: 'root',
  factory: () => readAuroraColors,
});
```
- [x] **Step 5: Komponente** `aurora-background.component.ts`:
```ts
import {
  ChangeDetectionStrategy, Component, DOCUMENT, DestroyRef, ElementRef, afterNextRender, inject, signal, viewChild,
} from '@angular/core';
import { AuroraMotion } from './aurora-motion';
import { AURORA_COLORS, AURORA_RENDERER, AuroraRenderer } from './aurora-renderer';

type AuroraState = 'moving' | 'still' | 'off' | 'unavailable';

@Component({
  selector: 'app-aurora-background',
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: {
    'aria-hidden': 'true',
    '[attr.data-state]': 'state()',
    '[attr.data-lost]': "lost() ? '' : null",
  },
  template: '<canvas #canvas></canvas>',
  styles: `
    :host { position: fixed; inset: 0; z-index: -1; pointer-events: none; }
    :host([data-state='off']), :host([data-state='unavailable']) { visibility: hidden; }
    canvas { display: block; width: 100%; height: 100%; }
  `,
})
export class AuroraBackgroundComponent {
  private readonly canvas = viewChild.required<ElementRef<HTMLCanvasElement>>('canvas');
  private readonly createRenderer = inject(AURORA_RENDERER);
  private readonly readColors = inject(AURORA_COLORS);
  private readonly document = inject(DOCUMENT);

  protected readonly state = signal<AuroraState>('off');
  protected readonly lost = signal(false);

  private renderer: AuroraRenderer | null = null;
  private motion: AuroraMotion | null = null;
  private readonly cleanups: (() => void)[] = [];

  constructor() {
    afterNextRender(() => this.run());
    inject(DestroyRef).onDestroy(() => this.stop());
  }

  private run(): void {
    const view = this.document.defaultView!;
    const motion = new AuroraMotion(
      {
        now: () => view.performance.now(),
        request: (callback) => view.requestAnimationFrame(callback),
        cancel: (id) => view.cancelAnimationFrame(id),
      },
      (time) => this.paint(time),
    );
    this.motion = motion;
    const reduced = view.matchMedia?.('(prefers-reduced-motion: reduce)');
    this.watch(view, () => motion.redraw(), reduced, () => motion.settle());
    motion.start(reduced?.matches ?? false);
  }

  /** Theme, Darstellung und Fenstergröße ändern das Bild, starten die Bewegung aber nicht neu. */
  private watch(view: Window, redraw: () => void, reduced: MediaQueryList | undefined, settle: () => void): void {
    const observer = new MutationObserver(redraw);
    observer.observe(this.document.documentElement, { attributeFilter: ['data-theme', 'data-bs-theme'] });
    this.cleanups.push(() => observer.disconnect());
    const listen = (target: EventTarget | undefined, type: string, listener: () => void) => {
      target?.addEventListener(type, listener);
      this.cleanups.push(() => target?.removeEventListener(type, listener));
    };
    listen(view, 'resize', redraw);
    listen(view.matchMedia?.('(prefers-color-scheme: dark)'), 'change', redraw);
    listen(reduced, 'change', () => { if (reduced?.matches) settle(); });
  }

  private paint(time: number): void {
    const canvas = this.canvas().nativeElement;
    const colors = this.readColors(canvas);
    if (!colors) return this.state.set('off');
    this.renderer ??= this.createRenderer(canvas, () => this.onLost());
    if (!this.renderer) {
      this.state.set('unavailable');
      return this.stop();
    }
    this.renderer.draw(time, colors);
    this.state.set(this.motion?.settled ? 'still' : 'moving');
  }

  private onLost(): void {
    this.lost.set(true);
    this.state.set('unavailable');
    this.stop();
  }

  private stop(): void {
    this.motion?.destroy();
    this.motion = null;
    this.cleanups.splice(0).forEach((cleanup) => cleanup());
    this.renderer?.dispose();
    this.renderer = null;
  }
}
```
Die Tests rufen `afterNextRender` über `render()` (`whenStable`) aus; jsdom hat `requestAnimationFrame`.
- [x] **Step 6: Einbau.** `app.routes.ts`: bei `login` und `register` `data: { aurora: true }`. `app.ts` (nach `router`; Importe `toSignal`, `map`, `AuroraBackgroundComponent` in `imports`):
```ts
  /** Nur Routen mit data.aurora zeigen den Effekt; zwischen ihnen bleibt er bestehen. */
  protected readonly aurora = toSignal(
    this.router.events.pipe(
      filter((event) => event instanceof NavigationEnd),
      map(() => this.router.routerState.snapshot.root.firstChild?.data['aurora'] === true),
    ),
    { initialValue: false },
  );
```
`app.html`, vor `<main>`:
```html
@if (aurora()) {
  @defer (on immediate) {
    <app-aurora-background />
  }
}
```
`styles.scss`, direkt nach dem Block `body:has(.auth-page)::before`:
```scss
// Zeichnet das Nordlicht, tritt der CSS-Schmuck zurück. Sonst bleibt er als Rückfall.
body:has(app-aurora-background:is([data-state="moving"], [data-state="still"]))::before {
  background: none;
}

// Nach Verlust der Grafikverbindung keine neue Bewegung beginnen. !important: sticht die Regeln je Theme.
body:has(app-aurora-background[data-lost])::before {
  animation: none !important;
}
```
- [x] **Step 7:** `npm run test:web`, `ThemeStyleTests` grün; `npm run build:web` ohne Budget-Warnung, eigener nachgeladener Chunk für die Komponente.

### Task 3: Browsertests und Aussehen

**Files:** Create: `Tests/E2E/AuroraTests.cs`; Modify: `Tests/E2E/ThemeTests.cs`, `Tests/spec-coverage.md`

- [x] **Step 1:** `Tests/E2E/AuroraTests.cs`:
```csharp
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace App.E2E;

public class AuroraTests
{
    // Zählt Zeichenbefehle und merkt sich die Grafikverbindungen; so ist "es wird nicht mehr gezeichnet" prüfbar.
    private const string Probe = """
        window.__draws = 0; window.__gl = [];
        const get = HTMLCanvasElement.prototype.getContext;
        HTMLCanvasElement.prototype.getContext = function (type, ...rest) {
            const context = get.call(this, type, ...rest);
            if (context && type === 'webgl' && !window.__gl.includes(context)) window.__gl.push(context);
            return context;
        };
        const draw = WebGLRenderingContext.prototype.drawArrays;
        WebGLRenderingContext.prototype.drawArrays = function (...args) { window.__draws++; return draw.apply(this, args); };
        """;

    private static ILocator Aurora(IPage page) => page.Locator("app-aurora-background");

    private static Task ExpectStateAsync(IPage page, string state, int timeout = 5000) =>
        Expect(Aurora(page)).ToHaveAttributeAsync("data-state", state, new() { Timeout = timeout });

    private static Task<int> DrawsAsync(IPage page) => page.EvaluateAsync<int>("() => window.__draws");

    private static Task<string> DecorationAsync(IPage page) =>
        page.EvaluateAsync<string>("() => getComputedStyle(document.body, '::before').backgroundImage");

    // Ein Streifen links neben der Karte: Dort ist außer dem Hintergrund nichts.
    private static Task<byte[]> BesideCardAsync(IPage page) =>
        page.ScreenshotAsync(new() { Clip = new() { X = 0, Y = 90, Width = 320, Height = 650 } });

    private static async Task<UiSession> OpenAsync(
        string path = "/login", string theme = "aurora", ReducedMotion motion = ReducedMotion.NoPreference, string script = Probe)
    {
        var session = await Browsers.NewSessionAsync();
        await session.DisableConditionalUiAsync();
        await session.Context.AddInitScriptAsync($"localStorage.getItem('colorTheme') ?? localStorage.setItem('colorTheme', '{theme}')");
        await session.Context.AddInitScriptAsync(script);
        await session.Page.EmulateMediaAsync(new() { ReducedMotion = motion });
        await session.Page.GotoAsync(path);
        await Expect(session.Page.GetByRole(AriaRole.Heading, new() { Level = 1 })).ToBeVisibleAsync();
        return session;
    }

    private static async Task AssertNothingIsDrawnAsync(IPage page)
    {
        var before = await DrawsAsync(page);
        await page.WaitForTimeoutAsync(800);
        await Assert.That(await DrawsAsync(page)).IsEqualTo(before);
    }

    [Test]
    [Arguments("/login")]
    [Arguments("/register")]
    public async Task Aurora_AppearsOnSignInAndRegistration(string path)
    {
        await using var session = await OpenAsync(path, motion: ReducedMotion.Reduce);
        var page = session.Page;

        await ExpectStateAsync(page, "still");

        // Der CSS-Schmuck ist zurückgetreten; was ohne das Element fehlt, stammt also vom Nordlicht.
        await Assert.That(await DecorationAsync(page)).IsEqualTo("none");
        var shown = await BesideCardAsync(page);
        await Aurora(page).EvaluateAsync("e => e.style.display = 'none'");
        await Assert.That((await BesideCardAsync(page)).SequenceEqual(shown)).IsFalse();
        // Bedienung unverändert: Der Effekt nimmt keine Klicks an.
        await Assert.That(await page.EvaluateAsync<string>("() => document.elementFromPoint(10, 400).tagName"))
            .IsNotEqualTo("CANVAS");
    }

    [Test]
    [Arguments("slate")]
    [Arguments("forest")]
    [Arguments("contrast")]
    public async Task CalmThemes_ShowNoAurora(string theme)
    {
        await using var session = await OpenAsync(theme: theme);

        await ExpectStateAsync(session.Page, "off");

        await Assert.That(await session.Page.EvaluateAsync<int>("() => window.__gl.length")).IsEqualTo(0);
    }

    [Test]
    public async Task Aurora_FollowsThemeAndAppearance()
    {
        await using var session = await OpenAsync(motion: ReducedMotion.Reduce);
        var page = session.Page;
        await ExpectStateAsync(page, "still");
        var light = await BesideCardAsync(page);

        await page.Field("Darstellung").SelectOptionAsync("dark");
        var dark = await BesideCardAsync(page);
        await page.EvaluateAsync("() => document.documentElement.setAttribute('data-theme', 'sunset')");
        var sunset = await BesideCardAsync(page);

        await Assert.That(dark.SequenceEqual(light)).IsFalse();
        await Assert.That(sunset.SequenceEqual(dark)).IsFalse();
        await page.EvaluateAsync("() => document.documentElement.setAttribute('data-theme', 'slate')");
        await ExpectStateAsync(page, "off");
        await page.EvaluateAsync("() => document.documentElement.setAttribute('data-theme', 'sunset')");
        await ExpectStateAsync(page, "still");
        await Assert.That((await BesideCardAsync(page)).SequenceEqual(sunset)).IsTrue();
        await AssertNothingIsDrawnAsync(page);
    }

    [Test]
    public async Task Aurora_ComesToRest()
    {
        await using var session = await OpenAsync();
        var page = session.Page;
        await ExpectStateAsync(page, "moving", 2000);
        var early = await BesideCardAsync(page);
        await page.WaitForTimeoutAsync(500);
        await Assert.That((await BesideCardAsync(page)).SequenceEqual(early)).IsFalse();

        // Spätestens 5 Sekunden nach dem Beginn; ein wenig Spielraum für den Testrechner.
        await ExpectStateAsync(page, "still", 5000);

        await AssertNothingIsDrawnAsync(page);
        var rest = await BesideCardAsync(page);
        await page.WaitForTimeoutAsync(500);
        await Assert.That((await BesideCardAsync(page)).SequenceEqual(rest)).IsTrue();
    }

    [Test]
    public async Task ReducedMotion_ShowsStillImage()
    {
        await using var session = await OpenAsync(motion: ReducedMotion.Reduce);

        await ExpectStateAsync(session.Page, "still", 2000);

        await Assert.That(await DrawsAsync(session.Page)).IsBetween(1, 2);
        await AssertNothingIsDrawnAsync(session.Page);
    }

    [Test]
    public async Task ReducedMotion_SwitchedOnWhileMoving_StopsAtOnce()
    {
        await using var session = await OpenAsync();
        await ExpectStateAsync(session.Page, "moving", 2000);

        await session.Page.EmulateMediaAsync(new() { ReducedMotion = ReducedMotion.Reduce });

        await ExpectStateAsync(session.Page, "still", 1000);
        await AssertNothingIsDrawnAsync(session.Page);
    }

    [Test]
    public async Task LeavingThePage_ReleasesTheAurora()
    {
        await using var session = await OpenAsync();
        var page = session.Page;
        await ExpectStateAsync(page, "moving", 2000);

        await page.GetByRole(AriaRole.Link, new() { Name = "Einstellungen" }).ClickAsync();

        await Expect(Aurora(page)).ToHaveCountAsync(0);
        await AssertNothingIsDrawnAsync(page);
        await Assert.That(await page.EvaluateAsync<bool>("() => window.__gl.every(c => c.isContextLost())")).IsTrue();
    }

    [Test]
    public async Task WithoutWebGl_SignInStillWorks()
    {
        const string blocked = """
            const get = HTMLCanvasElement.prototype.getContext;
            HTMLCanvasElement.prototype.getContext = function (type, ...rest) {
                return type === 'webgl' ? null : get.call(this, type, ...rest);
            };
            """;
        var address = await Ui.NewConfirmedAccountAsync();
        await using var session = await OpenAsync(script: blocked);
        var page = session.Page;

        await ExpectStateAsync(page, "unavailable");

        await Assert.That(await DecorationAsync(page)).Contains("radial-gradient");
        await Expect(page.GetByRole(AriaRole.Alert)).ToHaveCountAsync(0);
        await page.FillSignInAsync(address);
        await page.ExpectPathAsync("/profile");
    }

    [Test]
    public async Task LostContext_ShowsTheUsualBackground()
    {
        await using var session = await OpenAsync();
        var page = session.Page;
        await ExpectStateAsync(page, "moving", 2000);

        await page.EvaluateAsync("() => window.__gl[0].getExtension('WEBGL_lose_context').loseContext()");

        await ExpectStateAsync(page, "unavailable");
        await Assert.That(await DecorationAsync(page)).Contains("radial-gradient");
        await Assert.That(await page.EvaluateAsync<int>(
            "() => document.getAnimations().filter(a => a.effect.pseudoElement === '::before').length")).IsEqualTo(0);
    }
}
```
- [x] **Step 2:** In `ThemeTests.EveryTheme_IsReadable` direkt vor `await page.GotoAsync("/login");`:
```csharp
            await page.GotoAsync("/register");
            await Expect(page.Button("Registrieren")).ToBeVisibleAsync();
            await CheckAllThemesAsync(page, scheme, "Registrierung", findings);
```
- [x] **Step 3:** In `Tests/spec-coverage.md` acht Zeilen (alle `Tests/E2E/AuroraTests.cs`): „Nordlicht beim Anmelden und Registrieren“ → `Aurora_AppearsOnSignInAndRegistration`; „Ruhiges Theme ohne Nordlicht“ → `CalmThemes_ShowNoAurora`; „Nordlicht folgt Theme und Darstellung“ → `Aurora_FollowsThemeAndAppearance`; „Nordlicht kommt zur Ruhe“ → `Aurora_ComesToRest`; „Nordlicht bei reduzierter Bewegung“ → `ReducedMotion_ShowsStillImage`; „Nordlicht endet beim Verlassen der Seite“ → `LeavingThePage_ReleasesTheAurora`; „Gerät ohne Grafikunterstützung“ → `WithoutWebGl_SignInStillWorks`; „Grafikverbindung geht verloren“ → `LostContext_ShowsTheUsualBackground`.
- [x] **Step 4:** `dotnet test --project Tests/E2E` grün. **Rot-Nachweis** (die Komponente gibt es aus Task 2 schon): `<app-aurora-background />` in `app.html` auskommentieren → die `AuroraTests` sind rot; danach wiederherstellen. **Gegenprobe:** `settleDurationMs` auf 20000 → `Aurora_ComesToRest` rot; danach wiederherstellen und `git diff` prüfen.
- [x] **Step 5: Aussehen.** Mit einem Wegwerftest (danach löschen) Bilder der Anmeldung in Aurora, Abendrot und Beere (Hell, Dunkel, 320 px) im Standbild sowie ein Bild während der Bewegung; ansehen. Farben, Bandlage und Deckung dürfen nachjustiert werden, solange die Tests grün bleiben; Änderungen unter „Abweichungen“ notieren. Ausgewählte Bilder an den User schicken.

### Task 4: Doku und Abschluss

**Files:** Modify: `README.md`, `.claude/skills/ux-agent/SKILL.md`, `docs/manual-tests.md`, Spec, dieser Plan

- [x] **Step 1:** README: kurzer Abschnitt zum Nordlicht (Seiten, Themes, Standbild, Rückfall, Dateien). ux-agent-Skill: Erfahrungen aus der Umsetzung. `docs/manual-tests.md`: Zeile für echtes Handy und Safari (Aussehen, Flüssigkeit, Akku, „Bewegung reduzieren“). Spec: Status `in-progress (umgesetzt und getestet, Abnahme offen)`, DoD abhaken, soweit belegt.
- [x] **Step 2:** `find Tests -name 'Tmp*'` leer; `dotnet build App.slnx`; `dotnet test --solution App.slnx` dreimal grün; `npm run test:web && npm run build:web` grün, Startbundle notieren.
- [x] **Step 3: Commits** `feat(web): add northern lights to the sign-in and registration pages` (Code, Tests, Spec) und `docs: record stage 14 results` (README, Skill, Checkliste, Plan mit Ergebnissen und Abweichungen).

## Was danach offen bleibt
- Aussehen und Flüssigkeit auf echten Geräten, in Safari und Firefox: nur manuell prüfbar. Der Testbrowser zeichnet ohne Fenster, seine Leistung sagt nichts über echte Geräte.
- Nach Verlust der Grafikverbindung kommt der Effekt erst beim nächsten Öffnen der Seiten zurück.
- Die automatische Barrierefreiheitsprüfung bewertet Inhalte auf einem `canvas` nicht; deshalb steht kein Text direkt auf dem Effekt.

---

## Ergebnisse (2026-11-27)

Das Nordlicht ist umgesetzt. Der Product Owner hat es am 2026-11-27 abgenommen; die Spec ist archiviert. Die manuellen Prüfungen N1 bis N4 sind nicht als erledigt vermerkt.

**Prüfungen:** dreimal 486 von 486 .NET-Tests grün (davon 36 Browsertests), 176 von 176 Angular-Tests, `dotnet build` ohne Warnungen. Startbundle 454,85 kB, die Komponente wird als eigener Teil nachgeladen (7,43 kB). Keine neuen Pakete, keine Adressen fremder Server im Code. Unit- und Style-Tests vorher rot. Nachweise für die Browsertests: ohne das Element in `app.html` alle 12 Nordlicht-Tests rot; mit 20 s Bewegung nur `Aurora_ComesToRest` rot; beide Dateien danach bytegleich wiederhergestellt. Bilder von Aurora, Abendrot und Beere (Hell, Dunkel, 320 px, ohne seitliches Scrollen) angesehen.

**Abweichungen:**
- Der Shader aus Task 2, Step 4 bestand alle Tests, sah aber wie drei fast waagerechte, verschwommene Streifen mit Flecken aus. Neu abgestimmt: stärker gewellte Bänder mit scharfer Unterkante und hellem Saum, schräge Strahlen unterschiedlicher Länge, hellere und dunklere Abschnitte. Die Deckung wird weich statt hart begrenzt. Maßgeblich ist `aurora-renderer.ts`, nicht der Code oben.
- `highp`, wo verfügbar, weil die Rauschfunktion mit `mediump` auf manchen Handys Klötzchen erzeugen kann (nicht auf einem Gerät geprüft).
- Zusätzlicher Browsertest: „Bewegung reduzieren“ während der Bewegung eingeschaltet.

**Nicht geprüft:** echte Geräte, Safari, Firefox, Flüssigkeit und Akkuverbrauch (`docs/manual-tests.md`, N1 bis N4).

