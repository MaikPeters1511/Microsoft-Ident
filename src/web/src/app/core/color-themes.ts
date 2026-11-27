/** Dieselben Codes wie im Backend; ein Regeltest hält beide Listen und die Styles zusammen. */
export const colorThemes = ['aurora', 'slate', 'forest', 'sunset', 'berry', 'contrast'] as const;

export type ColorTheme = (typeof colorThemes)[number];

export const isColorTheme = (value: unknown): value is ColorTheme => colorThemes.includes(value as ColorTheme);
