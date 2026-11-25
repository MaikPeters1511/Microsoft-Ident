import { TestBed } from '@angular/core/testing';
import { App } from '../../src/web/src/app/app';

describe('App', () => {
  it('zeigt den Produktnamen im main-Bereich', async () => {
    const fixture = TestBed.createComponent(App);
    await fixture.whenStable();
    expect(fixture.nativeElement.querySelector('main h1')?.textContent?.trim()).toBe('App');
  });
});
