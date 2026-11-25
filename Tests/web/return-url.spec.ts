import { safeReturnUrl } from '../../src/web/src/app/core/return-url';

describe('safeReturnUrl', () => {
  it.each(['/profile', '/a?b=1'])('behält den internen Pfad %s', (url) => {
    expect(safeReturnUrl(url)).toBe(url);
  });

  it.each([
    null, '', 'profile', 'https://evil.test', '//evil.test', '/\\evil.test', 'javascript:alert(1)',
    '/\t/evil.test', '/\n/evil.test', '/login', '/login?returnUrl=%2Fprofile',
  ])('ersetzt %j durch das Profil', (url) => {
    expect(safeReturnUrl(url)).toBe('/profile');
  });
});
