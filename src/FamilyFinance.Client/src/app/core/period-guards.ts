export function canSaveLoadedCompetence(loaded: string | null | undefined, selected: string): boolean {
  return !!loaded && loaded === selected;
}

export interface GeneratedReportFilter {
  kind: string;
  year: number;
  month: number;
  view: string;
}

export function sameGeneratedReport(
  generated: GeneratedReportFilter | null,
  current: GeneratedReportFilter,
): boolean {
  if (!generated) {
    return false;
  }

  if (generated.kind !== current.kind || generated.year !== current.year || generated.view !== current.view) {
    return false;
  }

  return generated.kind === 'Annual' || generated.month === current.month;
}

export function netWorthAsOf(periodEnd: string | null | undefined, today = isoDate(new Date())): string | undefined {
  if (!periodEnd) {
    return undefined;
  }

  return periodEnd > today ? today : periodEnd;
}

function isoDate(value: Date): string {
  return `${value.getFullYear()}-${String(value.getMonth() + 1).padStart(2, '0')}-${String(value.getDate()).padStart(2, '0')}`;
}

export function monthEnd(year: number, month: number): string {
  const lastDay = new Date(year, month, 0).getDate();
  return `${year}-${String(month).padStart(2, '0')}-${String(lastDay).padStart(2, '0')}`;
}

export function previousCalendarMonth(now = new Date()): { year: number; month: number } {
  const previous = new Date(now.getFullYear(), now.getMonth() - 1, 1);
  return { year: previous.getFullYear(), month: previous.getMonth() + 1 };
}
