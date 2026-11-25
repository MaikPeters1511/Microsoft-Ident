const fallback = '/profile';

/** Nur interne Pfade; verhindert Weiterleitungen auf fremde Seiten (Open Redirect). */
export function safeReturnUrl(value: string | null): string {
  if (!value?.startsWith('/') || value.startsWith('//')) return fallback;
  // Browser behandeln "\" wie "/" und entfernen Tabs und Zeilenumbrüche aus URLs.
  if (/[\\\u0000-\u001f]/.test(value)) return fallback;
  return /^\/login(?:[/?#]|$)/.test(value) ? fallback : value;
}
