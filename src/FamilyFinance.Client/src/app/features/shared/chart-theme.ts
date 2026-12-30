export function chartPalette(): { text: string; muted: string; accent: string; warning: string; line: string } {
  const styles = getComputedStyle(document.documentElement);
  return {
    text: styles.getPropertyValue('--text').trim() || '#1c2430',
    muted: styles.getPropertyValue('--text-muted').trim() || '#5d6876',
    accent: styles.getPropertyValue('--accent').trim() || '#0f6e6b',
    warning: styles.getPropertyValue('--warning').trim() || '#b54708',
    line: styles.getPropertyValue('--line').trim() || '#ddd4c4',
  };
}

export function monthLabel(year: number, month: number): string {
  return new Date(year, month - 1, 1).toLocaleDateString('pt-BR', { month: 'short', year: '2-digit' });
}
