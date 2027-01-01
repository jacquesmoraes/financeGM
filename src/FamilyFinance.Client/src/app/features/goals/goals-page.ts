import { CurrencyPipe, DatePipe, DecimalPipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, inject, OnInit, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule } from '@angular/forms';
import { EChartsCoreOption } from 'echarts/core';
import { firstValueFrom } from 'rxjs';
import { readApiError } from '../../core/api-error';
import { FinanceApiService } from '../../core/finance-api.service';
import {
  GoalDto,
  GoalKind,
  GoalMetric,
  GoalOverviewDto,
  GoalStatus,
  GoalTrackingState,
  LiabilityDto,
  PatrimonialAssetDto,
} from '../../core/models';
import { monthEnd, netWorthAsOf } from '../../core/period-guards';
import { sortByLabel } from '../../core/sort-pt-br';
import { ThemeService } from '../../core/theme.service';
import { ChartPanel } from '../shared/chart-panel';
import { chartPalette } from '../shared/chart-theme';

@Component({
  selector: 'app-goals-page',
  imports: [CurrencyPipe, DatePipe, DecimalPipe, ReactiveFormsModule, ChartPanel],
  templateUrl: './goals-page.html',
  styleUrl: './goals-page.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class GoalsPage implements OnInit {
  private readonly api = inject(FinanceApiService);
  private readonly fb = inject(FormBuilder);
  private readonly theme = inject(ThemeService);

  readonly overview = signal<GoalOverviewDto | null>(null);
  readonly assets = signal<PatrimonialAssetDto[]>([]);
  readonly liabilities = signal<LiabilityDto[]>([]);
  readonly error = signal<string | null>(null);
  readonly saving = signal(false);
  readonly editingId = signal<string | null>(null);

  readonly kinds: { value: GoalKind; label: string }[] = [
    { value: 'Financial', label: 'Financeira' },
    { value: 'Qualitative', label: 'Qualitativa' },
    { value: 'Recurring', label: 'Recorrente' },
  ];
  readonly metrics: { value: GoalMetric; label: string }[] = [
    { value: 'Manual', label: 'Acompanhamento manual' },
    { value: 'MonthlyExpenses', label: 'Despesas do mês' },
    { value: 'MonthlyContributions', label: 'Aportes líquidos do mês' },
    { value: 'AnnualContributions', label: 'Aportes líquidos do ano' },
    { value: 'LiabilityPayoff', label: 'Quitação de passivo' },
    { value: 'NetWorth', label: 'Patrimônio líquido' },
    { value: 'EmergencyReserve', label: 'Reserva de emergência' },
  ];
  readonly statuses: { value: GoalStatus; label: string }[] = [
    { value: 'Open', label: 'Aberta' },
    { value: 'InProgress', label: 'Em andamento' },
    { value: 'Completed', label: 'Concluída' },
    { value: 'Cancelled', label: 'Cancelada' },
  ];

  readonly filterForm = this.fb.nonNullable.group({
    year: [2027],
    month: [1],
  });

  readonly goalForm = this.fb.nonNullable.group({
    name: [''],
    kind: ['Financial' as GoalKind],
    metric: ['MonthlyExpenses' as GoalMetric],
    status: ['Open' as GoalStatus],
    year: [2027],
    targetAmount: this.fb.control<number | null>(null),
    targetDate: [''],
    linkedAssetId: [''],
    linkedLiabilityId: [''],
    targetConfirmed: [false],
    notes: [''],
    isActive: [true],
  });

  readonly progressForm = this.fb.nonNullable.group({
    goalId: [''],
    referenceDate: [this.today()],
    amount: this.fb.control<number | null>(null),
    completed: [false],
    note: [''],
  });

  readonly years = [2026, 2027, 2028];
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

  readonly progressChart = computed<EChartsCoreOption>(() => {
    this.theme.theme();
    const data = (this.overview()?.goals ?? []).filter((item) => item.isActive && item.progressPercent !== null);
    const palette = chartPalette();
    return {
      color: [palette.accent],
      tooltip: { trigger: 'axis' },
      grid: { left: 48, right: 16, top: 24, bottom: 48 },
      xAxis: {
        type: 'category',
        data: data.map((item) => item.name),
        axisLabel: { color: palette.muted, rotate: 20 },
      },
      yAxis: {
        type: 'value',
        max: 100,
        axisLabel: { color: palette.muted },
        splitLine: { lineStyle: { color: palette.line } },
      },
      series: [{ name: 'Progresso', type: 'bar', data: data.map((item) => item.progressPercent) }],
    };
  });

  async ngOnInit(): Promise<void> {
    await this.reload();
  }

  async reload(): Promise<void> {
    try {
      const year = Number(this.filterForm.controls.year.value);
      const month = Number(this.filterForm.controls.month.value);
      const asOf = netWorthAsOf(this.referenceDate(year, month));
      const [overview, netWorth] = await Promise.all([
        firstValueFrom(this.api.goals(year, month)),
        firstValueFrom(this.api.netWorth(asOf)),
      ]);
      this.overview.set(overview);
      this.assets.set(sortByLabel(netWorth.assets, (item) => item.name));
      this.liabilities.set(sortByLabel(netWorth.liabilities, (item) => item.name));
      this.error.set(null);
    } catch (err) {
      this.error.set(readApiError(err, 'Não foi possível carregar as metas.'));
    }
  }

  async saveGoal(): Promise<void> {
    this.saving.set(true);
    try {
      const value = this.goalForm.getRawValue();
      await firstValueFrom(
        this.api.saveGoal(
          {
            name: value.name,
            kind: value.kind,
            metric: value.kind === 'Financial' ? value.metric : 'Manual',
            status: value.status,
            recurrence: value.kind === 'Recurring' ? 'Monthly' : 'None',
            year: Number(value.year),
            targetAmount: this.toAmount(value.targetAmount),
            targetDate: value.targetDate || null,
            linkedAssetId: value.linkedAssetId || null,
            linkedLiabilityId: value.linkedLiabilityId || null,
            targetConfirmed: value.targetConfirmed,
            notes: value.notes || null,
            isActive: value.isActive,
          },
          this.editingId() ?? undefined,
        ),
      );
      this.resetGoalForm();
      await this.reload();
    } catch (err) {
      this.error.set(readApiError(err, 'Não foi possível salvar a meta.'));
    } finally {
      this.saving.set(false);
    }
  }

  async saveProgress(): Promise<void> {
    const value = this.progressForm.getRawValue();
    if (!value.goalId) {
      return;
    }

    this.saving.set(true);
    try {
      await firstValueFrom(
        this.api.addGoalProgress(value.goalId, {
          referenceDate: value.referenceDate,
          amount: this.toAmount(value.amount),
          completed: value.completed,
          note: value.note || null,
        }),
      );
      this.progressForm.patchValue({ amount: null, completed: false, note: '', referenceDate: this.today() });
      await this.reload();
    } catch (err) {
      this.error.set(readApiError(err, 'Não foi possível registrar o acompanhamento.'));
    } finally {
      this.saving.set(false);
    }
  }

  editGoal(item: GoalDto): void {
    this.editingId.set(item.id);
    this.goalForm.patchValue({
      name: item.name,
      kind: item.kind,
      metric: item.metric,
      status: item.status,
      year: item.year,
      targetAmount: item.targetAmount,
      targetDate: item.targetDate ?? '',
      linkedAssetId: item.linkedAssetId ?? '',
      linkedLiabilityId: item.linkedLiabilityId ?? '',
      targetConfirmed: item.targetConfirmed,
      notes: item.notes ?? '',
      isActive: item.isActive,
    });
  }

  resetGoalForm(): void {
    this.editingId.set(null);
    this.goalForm.reset({
      name: '',
      kind: 'Financial',
      metric: 'MonthlyExpenses',
      status: 'Open',
      year: Number(this.filterForm.controls.year.value),
      targetAmount: null,
      targetDate: '',
      linkedAssetId: '',
      linkedLiabilityId: '',
      targetConfirmed: false,
      notes: '',
      isActive: true,
    });
  }

  kindLabel(kind: GoalKind): string {
    return this.kinds.find((item) => item.value === kind)?.label ?? kind;
  }

  metricLabel(metric: GoalMetric): string {
    return this.metrics.find((item) => item.value === metric)?.label ?? metric;
  }

  availableStatuses(): { value: GoalStatus; label: string }[] {
    const automatic = this.goalForm.controls.kind.value === 'Financial'
      && this.goalForm.controls.metric.value !== 'Manual';
    return automatic ? this.statuses.filter((status) => status.value !== 'Completed') : this.statuses;
  }

  statusLabel(status: GoalStatus): string {
    return this.statuses.find((item) => item.value === status)?.label ?? status;
  }

  trackingLabel(state: GoalTrackingState): string {
    switch (state) {
      case 'InsufficientData':
        return 'Sem dados suficientes';
      case 'WithinTargetSoFar':
        return 'Dentro da meta até o momento';
      case 'Achieved':
        return 'Meta atingida';
      case 'Exceeded':
        return 'Meta ultrapassada';
      case 'BelowTarget':
        return 'Ainda abaixo da meta';
      default:
        return 'Acompanhamento manual';
    }
  }

  private toAmount(value: number | string | null): number | null {
    if (value === null || value === undefined || value === '') {
      return null;
    }

    const amount = Number(value);
    return Number.isFinite(amount) ? amount : null;
  }

  private today(): string {
    const now = new Date();
    return `${now.getFullYear()}-${String(now.getMonth() + 1).padStart(2, '0')}-${String(now.getDate()).padStart(2, '0')}`;
  }

  private referenceDate(year: number, month: number): string {
    const end = monthEnd(year, month);
    const today = this.today();
    return end > today ? today : end;
  }
}
