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
