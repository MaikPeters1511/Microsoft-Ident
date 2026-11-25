import { ChangeDetectionStrategy, Component, computed, input } from '@angular/core';
import qrcode from 'qrcode-generator';

const quietZone = 4;

/** Wird lokal erzeugt: Der Schlüssel verlässt den Browser nicht. Kein innerHTML. */
@Component({
  selector: 'app-qr-code',
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <svg role="img" [attr.aria-label]="label()" [attr.viewBox]="'0 0 ' + code().size + ' ' + code().size"
      width="220" height="220" shape-rendering="crispEdges">
      <!-- Immer dunkel auf weiß, auch im dunklen Theme, sonst scheitern viele Scanner. -->
      <rect [attr.width]="code().size" [attr.height]="code().size" fill="#fff" />
      <path [attr.d]="code().path" fill="#000" />
    </svg>
  `,
})
export class QrCodeComponent {
  readonly value = input.required<string>();
  readonly label = input.required<string>();

  protected readonly code = computed(() => {
    const qr = qrcode(0, 'M');
    qr.addData(this.value());
    qr.make();
    const modules = qr.getModuleCount();
    let path = '';
    for (let row = 0; row < modules; row++)
      for (let column = 0; column < modules; column++)
        if (qr.isDark(row, column)) path += `M${column + quietZone} ${row + quietZone}h1v1h-1z`;
    return { size: modules + 2 * quietZone, path };
  });
}
