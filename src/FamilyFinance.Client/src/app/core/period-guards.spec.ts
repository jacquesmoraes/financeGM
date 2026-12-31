import { canSaveLoadedCompetence, monthEnd, netWorthAsOf, sameGeneratedReport } from './period-guards';

describe('period guards', () => {
  it('blocks budget save until the selected competence is loaded', () => {
    expect(canSaveLoadedCompetence('2026-01', '2026-02')).toBe(false);
    expect(canSaveLoadedCompetence(null, '2026-01')).toBe(false);
    expect(canSaveLoadedCompetence('2026-01', '2026-01')).toBe(true);
  });

  it('exports only the report already generated', () => {
    const generated = { kind: 'Monthly', year: 2026, month: 1, view: 'Competence' };
    expect(sameGeneratedReport(generated, { kind: 'Monthly', year: 2026, month: 2, view: 'Competence' })).toBe(false);
    expect(sameGeneratedReport(generated, generated)).toBe(true);
    expect(sameGeneratedReport(null, generated)).toBe(false);
  });

  it('uses the period end as the net worth reference', () => {
    expect(netWorthAsOf('2026-01-31', '2026-12-31')).toBe('2026-01-31');
    expect(netWorthAsOf('2026-12-31', '2026-12-15')).toBe('2026-12-15');
    expect(monthEnd(2026, 1)).toBe('2026-01-31');
  });
});
