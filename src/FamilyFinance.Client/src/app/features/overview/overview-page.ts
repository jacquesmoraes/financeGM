import { CurrencyPipe, DatePipe, DecimalPipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, inject, OnInit, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import { EChartsCoreOption } from 'echarts/core';
import { firstValueFrom } from 'rxjs';
import { FinanceApiService } from '../../core/finance-api.service';
import { AccountDto, CategoryDto, CreditCardDto, DashboardDto, GoalOverviewDto, InstitutionDto, MemberDto, NetWorthOverviewDto } from '../../core/models';
import { ThemeService } from '../../core/theme.service';
import { ChartPanel } from '../shared/chart-panel';
import { chartPalette, monthLabel } from '../shared/chart-theme';

@Component({
  selector: 'app-overview-page',
  imports: [CurrencyPipe, DatePipe, DecimalPipe, ReactiveFormsModule, RouterLink, ChartPanel],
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
  readonly members = signal<MemberDto[]>([]);
  readonly institutions = signal<InstitutionDto[]>([]);
  readonly accounts = signal<AccountDto[]>([]);
  readonly cards = signal<CreditCardDto[]>([]);
  readonly categories = signal<CategoryDto[]>([]);
  readonly error = signal<string | null>(null);
  readonly loading = signal(false);

  readonly form = this.fb.nonNullable.group({
    year: [new Date().getFullYear()],
    month: [new Date().getMonth() + 1],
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

  readonly monthlyChart = computed<EChartsCoreOption>(() => {
    this.theme.theme();
    const data = this.dashboard()?.monthly ?? [];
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

  readonly goalsChart = computed<EChartsCoreOption>(() => {
    this.theme.theme();
    const data = (this.goals()?.goals ?? []).filter((item) => item.isActive && item.progressPercent !== null);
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

  readonly categoryChart = computed<EChartsCoreOption>(() => {
    this.theme.theme();
    const data = this.dashboard()?.expensesByCategory ?? [];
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
    try {
      this.netWorth.set(await firstValueFrom(this.api.netWorth()));
    } catch {
      this.netWorth.set(null);
    }
  }

  async reload(): Promise<void> {
    this.loading.set(true);
    try {
      this.dashboard.set(await firstValueFrom(this.api.dashboard(this.query())));
      this.netWorth.set(await firstValueFrom(this.api.netWorth()));
      const form = this.form.getRawValue();
      this.goals.set(await firstValueFrom(this.api.goals(Number(form.year), Number(form.month))));
      this.error.set(null);
    } catch {
      this.error.set('Não foi possível carregar os indicadores.');
    } finally {
      this.loading.set(false);
    }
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

  balanceKindLabel(kind: string): string {
    if (kind === 'Historical') {
      return 'Saldo histórico declarado';
    }
    if (kind === 'Current') {
      return 'Saldo atual declarado';
    }
    return 'Saldo indisponível';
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
