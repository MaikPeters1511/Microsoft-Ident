import { ChangeDetectionStrategy, Component, input, output } from '@angular/core';

// Standalone ist Standard (kein `standalone: true`, kein CommonModule).
// Sichtbare Texte kommen bereits übersetzt (i18n DE/EN) von der Container-Component.
@Component({
  selector: 'app-[name]',
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <section class="card" [attr.aria-labelledby]="headingId()">
      <div class="card-body">
        <h2 class="card-title" [id]="headingId()">{{ heading() }}</h2>
        <p class="card-text">{{ description() }}</p>
        <button type="button" class="btn-solid theme-primary" (click)="confirmed.emit()">
          {{ actionLabel() }}
        </button>
      </div>
    </section>
  `
})
export class [Name]Component {
  readonly headingId = input.required<string>();
  readonly heading = input.required<string>();
  readonly description = input.required<string>();
  readonly actionLabel = input.required<string>();
  readonly confirmed = output<void>();
}
