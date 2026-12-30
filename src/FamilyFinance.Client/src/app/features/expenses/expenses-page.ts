import { CurrencyPipe, DatePipe, DecimalPipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, inject, OnInit, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import { EChartsCoreOption } from 'echarts/core';
import { firstValueFrom } from 'rxjs';
import { FinanceApiService } from '../../core/finance-api.service';
import { AccountDto, CategoryDto, CreditCardDto, ExpensesAnalysisDto, InstitutionDto, MemberDto } from '../../core/models';
import { ThemeService } from '../../core/theme.service';
import { ChartPanel } from '../shared/chart-panel';
import { chartPalette } from '../shared/chart-theme';

@Component({
  selector: 'app-expenses-page',
  imports: [CurrencyPipe, DatePipe, DecimalPipe, ReactiveFormsModule, RouterLink, ChartPanel],
  templateUrl: './expenses-page.html',
  styleUrl: './expenses-page.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ExpensesPage implements OnInit {
  private readonly api = inject(FinanceApiService);
  private readonly fb = inject(FormBuilder);
  private readonly router = inject(Router);
  private readonly theme = inject(ThemeService);

  readonly analysis = signal<ExpensesAnalysisDto | null>(null);
  readonly members = signal<MemberDto[]>([]);
  readonly institutions = signal<InstitutionDto[]>([]);
  readonly accounts = signal<AccountDto[]>([]);
  readonly cards = signal<CreditCardDto[]>([]);
  readonly categories = signal<CategoryDto[]>([]);
  readonly error = signal<string | null>(null);

  readonly form = this.fb.nonNullable.group({
    competenceMonth: [this.currentMonth()],
    holderUserId: [''],
    institutionId: [''],
    accountId: [''],
    creditCardId: [''],
    categoryId: [''],
  });

  readonly categoryChart = computed<EChartsCoreOption>(() => {
    this.theme.theme();
    const data = this.analysis()?.byCategory ?? [];
    const palette = chartPalette();
    return {
      tooltip: { trigger: 'axis' },
      grid: { left: 120, right: 16, top: 16, bottom: 28 },
      xAxis: {
        type: 'value',
        axisLabel: { color: palette.muted },
        splitLine: { lineStyle: { color: palette.line } },
      },
      yAxis: {
        type: 'category',
        data: data.map((item) => item.name).reverse(),
        axisLabel: { color: palette.muted },
      },
      series: [
        {
          type: 'bar',
          data: data.map((item) => item.amount).reverse(),
          itemStyle: { color: palette.accent },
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
    const value = this.form.getRawValue();
    try {
      this.analysis.set(
        await firstValueFrom(
          this.api.expenses(value.competenceMonth, {
            holderUserId: value.holderUserId || undefined,
            institutionId: value.institutionId || undefined,
            accountId: value.accountId || undefined,
            creditCardId: value.creditCardId || undefined,
            categoryId: value.categoryId || undefined,
          }),
        ),
      );
      this.error.set(null);
    } catch {
      this.error.set('Não foi possível carregar as despesas.');
    }
  }

  openCategory(categoryId: string | null): void {
    const value = this.form.getRawValue();
    void this.router.navigate(['/movimentacoes'], {
      queryParams: {
        competenceMonth: value.competenceMonth,
        cashFlow: 'Expense',
        categoryId,
        holderUserId: value.holderUserId || null,
        institutionId: value.institutionId || null,
        accountId: value.accountId || null,
        creditCardId: value.creditCardId || null,
      },
    });
  }

  private currentMonth(): string {
    const now = new Date();
    return `${now.getFullYear()}-${String(now.getMonth() + 1).padStart(2, '0')}`;
  }
}
