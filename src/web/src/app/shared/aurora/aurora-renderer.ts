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

// Drei Lichtvorhänge: wellige, scharfe Unterkante, darüber Strahlen unterschiedlicher Länge.
// Die Rauschfunktion braucht hohe Genauigkeit; mit mediump entstehen auf manchen Handys Klötzchen.
const fragmentSource = `
#ifdef GL_FRAGMENT_PRECISION_HIGH
precision highp float;
#else
precision mediump float;
#endif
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
  float drift = noise(vec2(x * 1.15 + n * 7.3, time * 0.2 + n));
  float center = 0.24 + 0.2 * n + 0.3 * (drift - 0.5) + 0.085 * sin(x * 2.3 + time * 0.55 + n * 2.4);
  float distance = uv.y - center;
  // Die Strahlen stehen leicht schräg und wehen seitlich.
  float lean = x + distance * 0.22 + 0.35 * noise(vec2(x * 1.7 - time * 0.16, n * 3.0));
  float fine = 0.62 * noise(vec2(lean * 21.0, time * 0.3 + n * 11.0)) + 0.38 * noise(vec2(lean * 53.0, time * 0.45 + n * 5.0));
  float height = noise(vec2(lean * 7.0 + n * 19.0, time * 0.18));
  float falloff = distance > 0.0 ? exp(-distance * mix(12.0, 3.6, height)) : exp(-distance * distance * 900.0);
  // Ein schmaler heller Saum hält die Unterkante zusammen.
  float hem = exp(-distance * distance * 1400.0);
  // Entlang des Bandes wechseln helle und fast dunkle Abschnitte.
  float patches = 0.5 + 0.85 * smoothstep(0.22, 0.78, noise(vec2(x * 1.4 - time * 0.12 + n * 31.0, n)));
  float light = (falloff * (0.34 + 1.65 * fine * fine) + hem * 0.5) * patches * tint.a;
  return vec4(tint.rgb * light, light);
}

void main() {
  vec2 uv = gl_FragCoord.xy / resolution;
  float aspect = resolution.x / resolution.y;
  vec4 sum = band(uv, aspect, 0.0, colors[0]) + band(uv, aspect, 1.0, colors[1]) + band(uv, aspect, 2.0, colors[2]);
  // Weich begrenzen: Ein harter Schnitt macht aus hellen Stellen flache Flecken.
  float alpha = 0.94 * (1.0 - exp(-sum.a * 1.45));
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
