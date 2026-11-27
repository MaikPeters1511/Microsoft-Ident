import { DOCUMENT, Injectable, inject, signal } from '@angular/core';
import { TranslocoService } from '@jsverse/transloco';
import { ColorTheme, isColorTheme } from './color-themes';

export type AppLanguage = 'de' | 'en';
export type AppTheme = 'system' | 'light' | 'dark';

@Injectable({ providedIn: 'root' })
export class PreferencesService {
  private readonly transloco = inject(TranslocoService);
  private readonly document = inject(DOCUMENT);
  private readonly _language = signal<AppLanguage>(this.initialLanguage());
  private readonly _theme = signal<AppTheme>(this.initialTheme());
  private readonly _colorTheme = signal<ColorTheme>(this.initialColorTheme());
  readonly colorTheme = this._colorTheme.asReadonly();
  readonly language = this._language.asReadonly();
  readonly theme = this._theme.asReadonly();

  constructor() {
    this.applyLanguage(this._language());
    this.applyTheme(this._theme());
    this.applyColorTheme(this._colorTheme());
  }

  setLanguage(language: AppLanguage): void {
    this._language.set(language);
    this.write('lang', language);
    this.applyLanguage(language);
  }

  setTheme(theme: AppTheme): void {
    this._theme.set(theme);
    this.write('theme', theme);
    this.applyTheme(theme);
  }

  setColorTheme(theme: ColorTheme): void {
    this._colorTheme.set(theme);
    this.write('colorTheme', theme);
    this.applyColorTheme(theme);
  }

  private applyColorTheme(theme: ColorTheme): void {
    this.document.documentElement.setAttribute('data-theme', theme);
  }

  private applyLanguage(language: AppLanguage): void {
    this.document.documentElement.lang = language;
    this.transloco.setActiveLang(language);
  }

  private applyTheme(theme: AppTheme): void {
    const root = this.document.documentElement;
    if (theme === 'system') root.removeAttribute('data-bs-theme');
    else root.setAttribute('data-bs-theme', theme);
  }

  private initialLanguage(): AppLanguage {
    const stored = this.read('lang');
    if (stored === 'de' || stored === 'en') return stored;
    return navigator.language.toLowerCase().startsWith('en') ? 'en' : 'de';
  }

  private initialColorTheme(): ColorTheme {
    const stored = this.read('colorTheme');
    return isColorTheme(stored) ? stored : 'aurora';
  }

  private initialTheme(): AppTheme {
    const stored = this.read('theme');
    return stored === 'light' || stored === 'dark' ? stored : 'system';
  }

  // Speicher kann gesperrt sein (Privatmodus, Richtlinien); dann gilt die Wahl nur für die Sitzung.
  private read(key: string): string | null {
    try { return localStorage.getItem(key); } catch { return null; }
  }

  private write(key: string, value: string): void {
    try { localStorage.setItem(key, value); } catch { return; }
  }
}
