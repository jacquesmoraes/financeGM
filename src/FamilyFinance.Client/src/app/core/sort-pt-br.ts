export function comparePtBr(left: string, right: string): number {
  return left.localeCompare(right, 'pt-BR', { sensitivity: 'base' });
}

export function sortByLabel<T>(items: readonly T[], label: (item: T) => string): T[] {
  return [...items].sort((left, right) => comparePtBr(label(left), label(right)));
}
