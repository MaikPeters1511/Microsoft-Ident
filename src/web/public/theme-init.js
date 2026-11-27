// Vor dem ersten Rendern anwenden, damit nichts aufblitzt.
try {
  const theme = localStorage.getItem('theme');
  if (theme === 'light' || theme === 'dark') document.documentElement.setAttribute('data-bs-theme', theme);
  const color = localStorage.getItem('colorTheme');
  if (['aurora', 'slate', 'forest', 'sunset', 'berry', 'contrast'].includes(color))
    document.documentElement.setAttribute('data-theme', color);
} catch { /* Speicher gesperrt: System-Theme gilt */ }
