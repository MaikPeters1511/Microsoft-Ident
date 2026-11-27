import { ComponentFixture } from '@angular/core/testing';
import { UserListPage } from '../../src/web/src/app/features/admin/user-list.page';
import { expectPost, render, setup, submit, type } from './testing';

const account = {
  id: 'id-1', email: 'max@example.test', displayName: 'Max', confirmed: true,
  roles: ['User', 'Administrator'], twoFactorEnabled: true, blocked: false,
};
const page = (items: unknown[], total = items.length, number = 1) => ({ items, page: number, pageSize: 20, total });

describe('Kontoliste', () => {
  beforeEach(() => setup());
  afterEach(() => {
    document.body.replaceChildren();
    vi.restoreAllMocks();
  });

  async function open(body: unknown = page([account], 21)) {
    const rendered = await render(UserListPage);
    expectPost(rendered.http, '/api/admin/users/search').flush(body as object);
    await rendered.fixture.whenStable();
    return rendered;
  }

  const click = async (fixture: ComponentFixture<unknown>, selector: string) => {
    (fixture.nativeElement as HTMLElement).querySelector<HTMLButtonElement>(selector)!.click();
    await fixture.whenStable();
  };

  it('zeigt Konten als beschriftete Tabelle mit Rollen und Status und meldet die Anzahl', async () => {
    const { element } = await open();

    expect(element.querySelector('table caption')).not.toBeNull();
    // Auf schmalen Anzeigen scrollt die Tabelle seitlich; das muss auch per Tastatur gehen.
    const region = element.querySelector('.table-responsive')!;
    expect([region.getAttribute('tabindex'), region.getAttribute('role'), region.getAttribute('aria-label')])
      .toEqual(['0', 'region', 'Konten']);
    expect(element.querySelectorAll('th[scope="col"]').length).toBe(4);
    expect(element.querySelector('tbody a')?.getAttribute('href')).toBe('/admin/users/id-1');
    expect(element.querySelector('tbody')?.textContent).toContain('Administrator');
    expect(element.querySelector('[role="status"]')?.textContent).toContain('21');
  });

  // Auf schmalen Anzeigen stehen die Zellen untereinander. Dabei ginge die Tabellenbedeutung verloren,
  // deshalb sind die Rollen ausdrücklich gesetzt, und jede Zelle trägt ihre Spaltenbezeichnung.
  it('bleibt auch gestapelt eine Tabelle und benennt jede Zelle', async () => {
    const { element } = await open();

    expect(element.querySelector('table')?.getAttribute('role')).toBe('table');
    expect(element.querySelectorAll('tr[role="row"]').length).toBe(2);
    expect(element.querySelectorAll('th[role="columnheader"]').length).toBe(4);
    expect(element.querySelector('tbody th')?.getAttribute('role')).toBe('rowheader');
    expect([...element.querySelectorAll('tbody td[role="cell"]')].map((cell) => cell.getAttribute('data-label')))
      .toEqual(['Anzeigename', 'Rollen', 'Status']);
  });

  it('sucht per POST, sodass der Suchbegriff nicht in der URL steht', async () => {
    const { fixture, http } = await open();

    await type(fixture, '#search', 'max@');
    await submit(fixture);

    const request = expectPost(http, '/api/admin/users/search');
    expect(request.request.method).toBe('POST');
    expect(request.request.body).toEqual({ search: 'max@', page: 1 });
    request.flush(page([]));
    await fixture.whenStable();
    expect((fixture.nativeElement as HTMLElement).textContent).toContain('Keine Konten gefunden');
  });

  it('blättert und sperrt die Schaltflächen an den Rändern', async () => {
    const { fixture, element, http } = await open();
    expect(element.querySelector<HTMLButtonElement>('[data-test="previous"]')!.disabled).toBe(true);

    await click(fixture, '[data-test="next"]');
    const request = expectPost(http, '/api/admin/users/search');
    expect(request.request.body).toEqual({ search: '', page: 2 });
    request.flush(page([account], 21, 2));
    await fixture.whenStable();

    expect(element.querySelector<HTMLButtonElement>('[data-test="next"]')!.disabled).toBe(true);
  });

  it.each([
    [{ code: 'admin.strong_authentication_required' }, 'Richte 2FA oder einen Passkey ein'],
    [null, 'keinen Zugriff'],
  ])('erklärt eine Ablehnung ohne Daten anzuzeigen', async (body, message) => {
    const rendered = await render(UserListPage);
    expectPost(rendered.http, '/api/admin/users/search').flush(body, { status: 403, statusText: 'Forbidden' });
    await rendered.fixture.whenStable();

    expect(rendered.element.querySelector('[role="alert"]')?.textContent).toContain(message);
    expect(rendered.element.querySelector('table')).toBeNull();
  });
});
