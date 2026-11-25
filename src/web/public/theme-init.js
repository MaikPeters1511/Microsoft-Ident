// Vor dem ersten Rendern anwenden, damit nichts aufblitzt.
try {
  const theme = localStorage.getItem('theme');
  if (theme === 'light' || theme === 'dark') document.documentElement.setAttribute('data-bs-theme', theme);
} catch { /* Speicher gesperrt: System-Theme gilt */ }
