export function chartPalette(): {
  text: string;
  muted: string;
  accent: string;
  warning: string;
  line: string;
  positive: string;
  danger: string;
} {
  const styles = getComputedStyle(document.documentElement);
  return {
    text: styles.getPropertyValue('--text').trim() || '#191919',
    muted: styles.getPropertyValue('--text-muted').trim() || '#737373',
    accent: styles.getPropertyValue('--accent').trim() || '#174c3c',
    warning: styles.getPropertyValue('--warning').trim() || '#b7791f',
    line: styles.getPropertyValue('--line').trim() || '#e5e5e5',
    positive: styles.getPropertyValue('--positive').trim() || '#218360',
    danger: styles.getPropertyValue('--danger').trim() || '#b94a48',
  };
}

export function monthLabel(year: number, month: number): string {
  return new Date(year, month - 1, 1).toLocaleDateString('pt-BR', { month: 'short', year: '2-digit' });
}
