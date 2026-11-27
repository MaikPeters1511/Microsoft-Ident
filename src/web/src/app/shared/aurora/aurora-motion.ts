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
