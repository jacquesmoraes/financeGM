import { CurrencyPipe, DatePipe, DecimalPipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, inject, OnInit, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import { EChartsCoreOption } from 'echarts/core';
import { firstValueFrom } from 'rxjs';
import { readApiError } from '../../core/api-error';
import { FinanceApiService } from '../../core/finance-api.service';
import { FinancialReportDto } from '../../core/models';
import { GeneratedReportFilter, sameGeneratedReport } from '../../core/period-guards';
import { ThemeService } from '../../core/theme.service';
import { ExpenseLabelRow } from '../../shared/expense-label-row';
import { ChartPanel } from '../shared/chart-panel';
import { chartPalette, monthLabel } from '../shared/chart-theme';

@Component({
  selector: 'app-reports-page',
  imports: [CurrencyPipe, DatePipe, DecimalPipe, ReactiveFormsModule, RouterLink, ChartPanel, ExpenseLabelRow],
  templateUrl: './reports-page.html',
  styleUrl: './reports-page.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ReportsPage implements OnInit {
  private readonly api = inject(FinanceApiService);
  private readonly fb = inject(FormBuilder);
  private readonly router = inject(Router);
  private readonly theme = inject(ThemeService);

  readonly report = signal<FinancialReportDto | null>(null);
  readonly error = signal<string | null>(null);
  readonly loading = signal(false);
  readonly downloading = signal(false);
  readonly generated = signal<GeneratedReportFilter | null>(null);
  private loadSeq = 0;

  readonly years = Array.from({ length: 6 }, (_, index) => new Date().getFullYear() - index);
  readonly months = [
    { value: 1, label: 'Janeiro' },
    { value: 2, label: 'Fevereiro' },
    { value: 3, label: 'Março' },
    { value: 4, label: 'Abril' },
    { value: 5, label: 'Maio' },
    { value: 6, label: 'Junho' },
    { value: 7, label: 'Julho' },
    { value: 8, label: 'Agosto' },
    { value: 9, label: 'Setembro' },
    { value: 10, label: 'Outubro' },
    { value: 11, label: 'Novembro' },
    { value: 12, label: 'Dezembro' },
  ];

  readonly form = this.fb.nonNullable.group({
    kind: ['Monthly'],
    year: [new Date().getFullYear()],
    month: [new Date().getMonth() + 1],
    view: ['Competence'],
  });

  readonly monthlyChart = computed<EChartsCoreOption>(() => {
    this.theme.theme();
    const data = this.report()?.monthly ?? [];
    const palette = chartPalette();
    return {
      color: [palette.accent, palette.warning],
      tooltip: { trigger: 'axis' },
      legend: { data: ['Receitas', 'Despesas'], textStyle: { color: palette.muted } },
      grid: { left: 48, right: 16, top: 36, bottom: 28 },
      xAxis: {
        type: 'category',
        data: data.map((item) => monthLabel(item.year, item.month)),
        axisLabel: { color: palette.muted },
        axisLine: { lineStyle: { color: palette.line } },
      },
      yAxis: {
        type: 'value',
        axisLabel: { color: palette.muted },
        splitLine: { lineStyle: { color: palette.line } },
      },
      series: [
        { name: 'Receitas', type: 'line', areaStyle: { opacity: 0.12 }, data: data.map((item) => item.income) },
        { name: 'Despesas', type: 'bar', data: data.map((item) => item.expenses) },
      ],
    };
  });

  readonly categoryChart = computed<EChartsCoreOption>(() => {
    this.theme.theme();
    const data = this.report()?.expensesByCategory ?? [];
    const palette = chartPalette();
    return {
      tooltip: { trigger: 'item' },
      legend: { bottom: 0, textStyle: { color: palette.muted } },
      series: [
        {
          type: 'pie',
          radius: ['46%', '70%'],
          data: data.map((item) => ({ name: item.name, value: item.amount, categoryId: item.categoryId })),
          label: { color: palette.text },
        },
      ],
    };
  });

  canExport(): boolean {
    const current = this.form.getRawValue();
    return sameGeneratedReport(this.generated(), {
      kind: current.kind,
      year: Number(current.year),
      month: Number(current.month),
      view: current.view,
    });
  }

  async ngOnInit(): Promise<void> {
    await this.reload();
  }

  async reload(): Promise<void> {
    const seq = ++this.loadSeq;
    this.loading.set(true);
    try {
      const value = this.form.getRawValue();
      const report =
        value.kind === 'Annual'
          ? await firstValueFrom(this.api.annualReport(value.year, value.view))
          : await firstValueFrom(this.api.monthlyReport(value.year, value.month, value.view));
      if (seq !== this.loadSeq) {
        return;
      }

      this.report.set(report);
      this.generated.set({
        kind: value.kind,
        year: Number(value.year),
        month: Number(value.month),
        view: value.view,
      });
      this.error.set(null);
    } catch (err) {
      if (seq !== this.loadSeq) {
        return;
      }

      this.error.set(readApiError(err, 'Não foi possível carregar o relatório.'));
    } finally {
      if (seq === this.loadSeq) {
        this.loading.set(false);
      }
    }
  }

  openMovements(categoryId?: string | null): void {
    const report = this.report();
    if (!report) {
      return;
    }

    const useCompetence = report.dateBasis === 'CompetenceMonth';
    void this.router.navigate(['/movimentacoes'], {
      queryParams: {
        from: useCompetence ? null : report.from,
        to: useCompetence ? null : report.to,
        competenceMonth: useCompetence && report.kind === 'Monthly' ? report.from.slice(0, 7) : null,
        competenceFrom: useCompetence && report.kind === 'Annual' ? report.from.slice(0, 7) : null,
        competenceTo: useCompetence && report.kind === 'Annual' ? report.to.slice(0, 7) : null,
        categoryId: categoryId || null,
      },
    });
  }

  onCategoryClick(event: unknown): void {
    const categoryId = (event as { data?: { categoryId?: string | null } }).data?.categoryId;
    this.openMovements(categoryId ?? undefined);
  }

  async download(kind: 'pdf' | 'csv' | 'json'): Promise<void> {
    const current = this.form.getRawValue();
    const generated = this.generated();
    if (!sameGeneratedReport(generated, {
      kind: current.kind,
      year: Number(current.year),
      month: Number(current.month),
      view: current.view,
    })) {
      this.error.set('Gere o relatório novamente antes de exportar. O filtro atual ainda não é o relatório visível.');
      return;
    }

    const value = generated!;
    this.downloading.set(true);
    try {
      const file =
        kind === 'pdf'
          ? await firstValueFrom(
              value.kind === 'Annual'
                ? this.api.annualReportPdf(value.year, value.view)
                : this.api.monthlyReportPdf(value.year, value.month, value.view),
            )
          : await firstValueFrom(
              this.api.exportMovements(kind, value.year, value.kind === 'Annual' ? undefined : value.month, value.view),
            );
      const stamp = value.kind === 'Annual' ? String(value.year) : `${value.year}-${String(value.month).padStart(2, '0')}`;
      const name =
        kind === 'pdf'
          ? `relatorio-${value.kind === 'Annual' ? 'anual' : 'mensal'}-${stamp}.pdf`
          : `movimentacoes-${stamp}.${kind}`;
      this.saveBlob(file, name);
      this.error.set(null);
    } catch (err) {
      this.error.set(readApiError(err, 'Não foi possível exportar o relatório.'));
    } finally {
      this.downloading.set(false);
    }
  }

  private saveBlob(file: Blob, name: string): void {
    const url = URL.createObjectURL(file);
    const link = document.createElement('a');
    link.href = url;
    link.download = name;
    link.click();
    URL.revokeObjectURL(url);
  }
}
