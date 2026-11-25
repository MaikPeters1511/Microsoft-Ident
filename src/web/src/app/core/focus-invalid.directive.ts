import { Directive, ElementRef, Injector, afterNextRender, inject } from '@angular/core';

/** Nach dem Absenden zum ersten fehlerhaften Feld: Screenreader lesen dann Beschriftung und Fehlermeldung. */
@Directive({ selector: 'form[appFocusInvalid]', host: { '(submit)': 'focusFirstInvalid()' } })
export class FocusInvalidDirective {
  private readonly form = inject<ElementRef<HTMLFormElement>>(ElementRef);
  private readonly injector = inject(Injector);

  protected focusFirstInvalid(): void {
    // Erst nach dem Rendern stehen aria-invalid und die Meldung im DOM.
    afterNextRender(
      () => this.form.nativeElement.querySelector<HTMLElement>('[aria-invalid="true"]')?.focus(),
      { injector: this.injector },
    );
  }
}
