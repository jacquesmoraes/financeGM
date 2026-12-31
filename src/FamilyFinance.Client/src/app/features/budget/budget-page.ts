import { CurrencyPipe, DecimalPipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, inject, OnInit, signal } from '@angular/core';
import { FormArray, FormBuilder, FormControl, FormGroup, ReactiveFormsModule } from '@angular/forms';
import { EChartsCoreOption } from 'echarts/core';
import { firstValueFrom } from 'rxjs';
import { readApiError } from '../../core/api-error';
import { FinanceApiService } from '../../core/finance-api.service';
import { BudgetOverviewDto } from '../../core/models';
import { canSaveLoadedCompetence } from '../../core/period-guards';
import { ThemeService } from '../../core/theme.service';
import { ChartPanel } from '../shared/chart-panel';
import { chartPalette } from '../shared/chart-theme';

type CategoryLimitGroup = FormGroup<{
  categoryId: FormControl<string>;
  displayName: FormControl<string>;
  limitAmount: FormControl<number | null>;
}>;

@Component({
  selector: 'app-budget-page',
  imports: [CurrencyPipe, DecimalPipe, ReactiveFormsModule, ChartPanel],
  templateUrl: './budget-page.html',
  styleUrl: './budget-page.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class BudgetPage implements OnInit {
  private readonly api = inject(FinanceApiService);
  private readonly fb = inject(FormBuilder);
  private readonly theme = inject(ThemeService);

  readonly budget = signal<BudgetOverviewDto | null>(null);
  readonly error = signal<string | null>(null);
  readonly saving = signal(false);
  private loadSeq = 0;

  readonly form = this.fb.nonNullable.group({
    competenceMonth: [this.currentMonth()],
    familyExpenseLimit: this.fb.control<number | null>(null),
    monthlyContributionTarget: this.fb.control<number | null>(null),
    annualContributionTarget: this.fb.control<number | null>(null),
    categoryLimits: this.fb.array<CategoryLimitGroup>([]),
  });

  readonly evolutionChart = computed<EChartsCoreOption>(() => {
    this.theme.theme();
    const data = this.budget()?.evolution ?? [];
    const palette = chartPalette();
    return {
      color: [palette.accent, palette.warning],
      tooltip: { trigger: 'axis' },
      legend: { data: ['Planejado', 'Realizado'], textStyle: { color: palette.muted } },
      grid: { left: 48, right: 16, top: 36, bottom: 28 },
      xAxis: {
        type: 'category',
        data: data.map((item) => item.competenceMonth),
        axisLabel: { color: palette.muted },
      },
      yAxis: {
        type: 'value',
        axisLabel: { color: palette.muted },
        splitLine: { lineStyle: { color: palette.line } },
      },
      series: [
        { name: 'Planejado', type: 'line', data: data.map((item) => item.plannedExpenses) },
        { name: 'Realizado', type: 'bar', data: data.map((item) => item.realizedExpenses) },
      ],
    };
  });

  get categoryLimits(): FormArray<CategoryLimitGroup> {
    return this.form.controls.categoryLimits;
  }

  canSave(): boolean {
    return canSaveLoadedCompetence(this.budget()?.competenceMonth, this.form.controls.competenceMonth.value);
  }

  async ngOnInit(): Promise<void> {
    await this.reload();
  }

  async reload(): Promise<void> {
    const seq = ++this.loadSeq;
    const competenceMonth = this.form.controls.competenceMonth.value;
    try {
      const overview = await firstValueFrom(this.api.budget(competenceMonth));
      if (seq !== this.loadSeq) {
        return;
      }

      this.budget.set(overview);
      this.patchForm(overview);
      this.error.set(null);
    } catch (err) {
      if (seq !== this.loadSeq) {
        return;
      }

      this.budget.set(null);
      this.error.set(readApiError(err, 'Não foi possível carregar o orçamento.'));
    }
  }

  async save(): Promise<void> {
    const loaded = this.budget()?.competenceMonth;
    if (!canSaveLoadedCompetence(loaded, this.form.controls.competenceMonth.value)) {
      this.error.set('Carregue a competência selecionada antes de salvar o orçamento.');
      return;
    }

    this.saving.set(true);
    try {
      const value = this.form.getRawValue();
      const competenceMonth = loaded!;
      const overview = await firstValueFrom(
        this.api.saveBudget({
          competenceMonth,
          familyExpenseLimit: this.toAmount(value.familyExpenseLimit),
          monthlyContributionTarget: this.toAmount(value.monthlyContributionTarget),
          annualContributionTarget: this.toAmount(value.annualContributionTarget),
          categoryLimits: value.categoryLimits.map((item) => ({
            categoryId: item.categoryId,
            limitAmount: this.toAmount(item.limitAmount),
          })),
        }),
      );
      this.budget.set(overview);
      this.patchForm(overview);
      this.error.set(null);
    } catch (err) {
      this.error.set(readApiError(err, 'Não foi possível salvar o orçamento.'));
    } finally {
      this.saving.set(false);
    }
  }

  statusOf(categoryId: string) {
    return this.budget()?.categories.find((item) => item.categoryId === categoryId) ?? null;
  }

  private patchForm(overview: BudgetOverviewDto): void {
    this.form.patchValue({
      familyExpenseLimit: overview.familyExpenseLimit,
      monthlyContributionTarget: overview.monthlyContributionTarget,
      annualContributionTarget: overview.annualContributionTarget,
    });
    this.categoryLimits.clear();
    for (const category of overview.categories.filter((item) => item.categoryId !== '00000000-0000-0000-0000-000000000000')) {
      this.categoryLimits.push(
        this.fb.nonNullable.group({
          categoryId: [category.categoryId],
          displayName: [category.displayName],
          limitAmount: this.fb.control<number | null>(category.planned),
        }),
      );
    }
  }

  private toAmount(value: number | string | null): number | null {
    if (value === null || value === undefined || value === '') {
      return null;
    }

    const amount = Number(value);
    return Number.isFinite(amount) ? amount : null;
  }

  private currentMonth(): string {
    const now = new Date();
    return `${now.getFullYear()}-${String(now.getMonth() + 1).padStart(2, '0')}`;
  }
}
