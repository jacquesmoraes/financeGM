import { CurrencyPipe, DatePipe, DecimalPipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, inject, OnInit, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import { EChartsCoreOption } from 'echarts/core';
import { firstValueFrom } from 'rxjs';
import { FinanceApiService } from '../../core/finance-api.service';
import {
  AccountDto,
  CardOverviewDto,
  CategoryDto,
  CreditCardDto,
  DashboardDto,
  GoalOverviewDto,
  InstitutionDto,
  MemberDto,
  NetWorthOverviewDto,
  TransactionDto,
} from '../../core/models';
import { netWorthAsOf, previousCalendarMonth } from '../../core/period-guards';
import { needsReview } from '../../core/review';
import { ThemeService } from '../../core/theme.service';
import { ExpenseLabelRow } from '../../shared/expense-label-row';
import { ChartPanel } from '../shared/chart-panel';
import { chartPalette, monthLabel } from '../shared/chart-theme';

@Component({
  selector: 'app-overview-page',
  imports: [CurrencyPipe, DatePipe, DecimalPipe, ReactiveFormsModule, RouterLink, ChartPanel, ExpenseLabelRow],
  templateUrl: './overview-page.html',
  styleUrl: './overview-page.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class OverviewPage implements OnInit {
  private readonly api = inject(FinanceApiService);
  private readonly fb = inject(FormBuilder);
  private readonly router = inject(Router);
  private readonly theme = inject(ThemeService);

  readonly dashboard = signal<DashboardDto | null>(null);
  readonly netWorth = signal<NetWorthOverviewDto | null>(null);
  readonly goals = signal<GoalOverviewDto | null>(null);
  readonly recent = signal<TransactionDto[]>([]);
  readonly cardSummaries = signal<CardOverviewDto[]>([]);
  readonly members = signal<MemberDto[]>([]);
  readonly institutions = signal<InstitutionDto[]>([]);
  readonly accounts = signal<AccountDto[]>([]);
  readonly cards = signal<CreditCardDto[]>([]);
  readonly categories = signal<CategoryDto[]>([]);
  readonly error = signal<string | null>(null);
  readonly loading = signal(false);
  readonly filtersOpen = signal(false);
  readonly reviewCount = signal(0);

  private readonly defaultPeriod = previousCalendarMonth();

  readonly form = this.fb.nonNullable.group({
    year: [this.defaultPeriod.year],
    month: [this.defaultPeriod.month],
    from: [''],
    to: [''],
    view: ['Competence'],
    holderUserId: [''],
    institutionId: [''],
    accountId: [''],
    creditCardId: [''],
    categoryId: [''],
  });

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

  readonly comparisonChart = computed<EChartsCoreOption>(() => {
    this.theme.theme();
    const data = this.dashboard();
    const palette = chartPalette();
    const checkingTotal = data ? this.checkingTotal(data) : null;
    return {
      color: [palette.accent, palette.warning, palette.danger],
      tooltip: { trigger: 'axis' },
      grid: { left: 52, right: 12, top: 16, bottom: 28 },
      xAxis: {
        type: 'category',
        data: ['Resultado', 'Caixa do período', 'Saldo das contas'],
        axisLabel: { color: palette.muted, interval: 0 },
        axisLine: { lineStyle: { color: palette.line } },
        axisTick: { show: false },
      },
      yAxis: {
        type: 'value',
        axisLabel: { color: palette.muted },
        splitLine: { lineStyle: { color: palette.line } },
      },
      series: [
        {
          type: 'bar',
          barWidth: 36,
          data: [
            { value: data?.result ?? 0, itemStyle: { color: (data?.result ?? 0) >= 0 ? palette.positive : palette.danger } },
            { value: data?.cashMovement ?? 0, itemStyle: { color: (data?.cashMovement ?? 0) >= 0 ? palette.positive : palette.warning } },
            { value: checkingTotal ?? 0, itemStyle: { color: (checkingTotal ?? 0) >= 0 ? palette.positive : palette.danger } },
          ],
          itemStyle: { borderRadius: [4, 4, 0, 0] },
        },
      ],
    };
  });

  readonly checkingHistoryChart = computed<EChartsCoreOption>(() => {
    this.theme.theme();
    const data = this.dashboard()?.checkingBalanceHistory ?? [];
    const palette = chartPalette();
    return {
      color: [palette.positive, palette.accent],
      tooltip: { trigger: 'axis' },
      legend: { data: ['Resultado', 'Saldo das contas'], top: 0, textStyle: { color: palette.muted }, itemWidth: 10, itemHeight: 10 },
      grid: { left: 52, right: 16, top: 36, bottom: 28 },
      xAxis: {
        type: 'category',
        data: data.map((item) => monthLabel(item.year, item.month)),
        axisLabel: { color: palette.muted },
        axisLine: { lineStyle: { color: palette.line } },
        axisTick: { show: false },
      },
      yAxis: {
        type: 'value',
        axisLabel: { color: palette.muted },
        splitLine: { lineStyle: { color: palette.line } },
      },
      series: [
        { name: 'Resultado', type: 'line', smooth: true, symbol: 'circle', symbolSize: 6, lineStyle: { width: 2 }, data: data.map((item) => item.result) },
        {
          name: 'Saldo das contas',
          type: 'line',
          smooth: true,
          symbol: 'circle',
          symbolSize: 6,
          lineStyle: { width: 2 },
          data: data.map((item) => item.closingBalance),
        },
      ],
    };
  });

  readonly monthlyChart = computed<EChartsCoreOption>(() => {
    this.theme.theme();
    const data = this.dashboard()?.monthly ?? [];
    const palette = chartPalette();
    return {
      color: [palette.positive, palette.danger],
      tooltip: { trigger: 'axis' },
      legend: { data: ['Receitas', 'Despesas'], textStyle: { color: palette.muted }, itemWidth: 10, itemHeight: 10 },
      grid: { left: 44, right: 12, top: 32, bottom: 24 },
      xAxis: {
        type: 'category',
        data: data.map((item) => monthLabel(item.year, item.month)),
        axisLabel: { color: palette.muted },
        axisLine: { lineStyle: { color: palette.line } },
        axisTick: { show: false },
      },
      yAxis: {
        type: 'value',
        axisLabel: { color: palette.muted },
        splitLine: { lineStyle: { color: palette.line } },
      },
      series: [
        { name: 'Receitas', type: 'line', smooth: true, symbol: 'circle', symbolSize: 6, lineStyle: { width: 2 }, data: data.map((item) => item.income) },
        { name: 'Despesas', type: 'bar', barWidth: 14, itemStyle: { borderRadius: [4, 4, 0, 0] }, data: data.map((item) => item.expenses) },
      ],
    };
  });

  readonly categoryChart = computed<EChartsCoreOption>(() => {
    this.theme.theme();
    const data = [...(this.dashboard()?.expensesByCategory ?? [])].sort((a, b) => b.amount - a.amount).slice(0, 8);
    const palette = chartPalette();
    return {
      tooltip: { trigger: 'axis' },
      grid: { left: 108, right: 16, top: 8, bottom: 8 },
      xAxis: {
        type: 'value',
        axisLabel: { color: palette.muted },
        splitLine: { lineStyle: { color: palette.line } },
      },
      yAxis: {
        type: 'category',
        data: data.map((item) => item.name).reverse(),
        axisLabel: { color: palette.muted },
        axisLine: { show: false },
        axisTick: { show: false },
      },
      series: [
        {
          type: 'bar',
          barWidth: 12,
          itemStyle: { color: palette.accent, borderRadius: [0, 4, 4, 0] },
          data: data.map((item) => ({ value: item.amount, categoryId: item.categoryId })).reverse(),
        },
      ],
    };
  });

  async ngOnInit(): Promise<void> {
    const [members, institutions, accounts, cards, categories] = await Promise.all([
      firstValueFrom(this.api.members()),
      firstValueFrom(this.api.institutions()),
      firstValueFrom(this.api.accounts()),
      firstValueFrom(this.api.creditCards()),
      firstValueFrom(this.api.categories()),
    ]);
    this.members.set(members);
    this.institutions.set(institutions);
    this.accounts.set(accounts);
    this.cards.set(cards);
    this.categories.set(categories);
    await this.reload();
  }

  async reload(): Promise<void> {
    this.loading.set(true);
    try {
      const dashboard = await firstValueFrom(this.api.dashboard(this.query()));
      this.dashboard.set({
        ...dashboard,
        checkingAccounts: dashboard.checkingAccounts ?? [],
        checkingBalanceHistory: dashboard.checkingBalanceHistory ?? [],
      });
      this.netWorth.set(await firstValueFrom(this.api.netWorth(netWorthAsOf(dashboard.to))));
      const form = this.form.getRawValue();
      this.goals.set(await firstValueFrom(this.api.goals(Number(form.year), Number(form.month))));
      const params = this.movementParams();
      const recent = await firstValueFrom(this.api.transactions({
        from: params.from ?? undefined,
        to: params.to ?? undefined,
        competenceMonth: params.competenceMonth ?? undefined,
        accountId: params.accountId ?? undefined,
        creditCardId: params.creditCardId ?? undefined,
        institutionId: params.institutionId ?? undefined,
        holderUserId: params.holderUserId ?? undefined,
        categoryId: params.categoryId ?? undefined,
      }));
      this.reviewCount.set(recent.filter(needsReview).length);
      this.recent.set(recent.slice(0, 8));
      this.cardSummaries.set(await firstValueFrom(this.api.cardOverviews()));
      this.error.set(null);
    } catch {
      this.error.set('Não foi possível carregar os indicadores.');
    } finally {
      this.loading.set(false);
    }
  }

  toggleFilters(): void {
    this.filtersOpen.update((open) => !open);
  }

  changeLabel(value: number | null): string {
    if (value === null) {
      return 'Sem comparação';
    }

    const sign = value > 0 ? '+' : '';
    return `${sign}${value.toLocaleString('pt-BR', { maximumFractionDigits: 1 })}% vs período anterior`;
  }

  openMovements(cashFlow?: string, categoryId?: string | null): void {
    void this.router.navigate(['/movimentacoes'], {
      queryParams: this.movementParams(cashFlow, categoryId),
    });
  }

  onMonthlyClick(event: unknown): void {
    const index = (event as { dataIndex?: number }).dataIndex;
    const point = this.dashboard()?.monthly[index ?? -1];
    if (!point) {
      return;
    }

    const dashboard = this.dashboard();
    if (dashboard?.dateBasis === 'CompetenceMonth') {
      void this.router.navigate(['/movimentacoes'], {
        queryParams: this.movementParams(undefined, undefined, `${point.year}-${String(point.month).padStart(2, '0')}`),
      });
      return;
    }

    const from = `${point.year}-${String(point.month).padStart(2, '0')}-01`;
    const lastDay = new Date(point.year, point.month, 0).getDate();
    const to = `${point.year}-${String(point.month).padStart(2, '0')}-${String(lastDay).padStart(2, '0')}`;
    void this.router.navigate(['/movimentacoes'], {
      queryParams: { ...this.movementParams(), from, to, competenceMonth: null },
    });
  }

  onCategoryClick(event: unknown): void {
    const categoryId = (event as { data?: { categoryId?: string | null } }).data?.categoryId;
    this.openMovements('Expense', categoryId ?? undefined);
  }

  checkingTotal(data: DashboardDto): number | null {
    const amounts = (data.checkingAccounts ?? [])
      .map((item) => item.closingBalance)
      .filter((amount): amount is number => amount !== null);
    return amounts.length === 0 ? null : amounts.reduce((sum, amount) => sum + amount, 0);
  }

  balanceKindLabel(kind: string): string {
    if (kind === 'Historical') {
      return 'Saldo histórico da conta';
    }
    if (kind === 'Current') {
      return 'Saldo atual da conta';
    }
    return 'Saldo da conta indisponível';
  }

  signedAmount(item: TransactionDto): number {
    return (item.direction === 'Outflow' ? -1 : 1) * item.amount;
  }

  meterWidth(progressPercent: number | null): number {
    if (progressPercent === null || progressPercent <= 0) {
      return 0;
    }

    return Math.min(progressPercent, 100);
  }

  private movementParams(cashFlow?: string, categoryId?: string | null, competenceMonth?: string) {
    const dashboard = this.dashboard();
    const useCompetence = dashboard?.dateBasis === 'CompetenceMonth';
    const month =
      competenceMonth ||
      (useCompetence && dashboard ? `${dashboard.from.slice(0, 7)}` : null);
    return {
      from: useCompetence ? null : dashboard?.from || null,
      to: useCompetence ? null : dashboard?.to || null,
      competenceMonth: useCompetence ? month : null,
      cashFlow: cashFlow || null,
      categoryId: categoryId || this.form.controls.categoryId.value || null,
      accountId: this.form.controls.accountId.value || null,
      creditCardId: this.form.controls.creditCardId.value || null,
      institutionId: this.form.controls.institutionId.value || null,
      holderUserId: this.form.controls.holderUserId.value || null,
    };
  }

  private query() {
    const value = this.form.getRawValue();
    if (value.from && value.to) {
      return {
        from: value.from,
        to: value.to,
        view: 'Cash',
        holderUserId: value.holderUserId || undefined,
        institutionId: value.institutionId || undefined,
        accountId: value.accountId || undefined,
        creditCardId: value.creditCardId || undefined,
        categoryId: value.categoryId || undefined,
      };
    }

    return {
      year: Number(value.year),
      month: Number(value.month),
      view: value.view || 'Competence',
      holderUserId: value.holderUserId || undefined,
      institutionId: value.institutionId || undefined,
      accountId: value.accountId || undefined,
      creditCardId: value.creditCardId || undefined,
      categoryId: value.categoryId || undefined,
    };
  }
}
