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
