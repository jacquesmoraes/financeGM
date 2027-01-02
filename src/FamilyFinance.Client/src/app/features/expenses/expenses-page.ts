import { CurrencyPipe, DatePipe, DecimalPipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, inject, OnInit, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import { ExpenseLabelRow } from '../../shared/expense-label-row';
import { firstValueFrom } from 'rxjs';
import { FinanceApiService } from '../../core/finance-api.service';
import { previousCalendarMonth } from '../../core/period-guards';
import {
  AccountDto,
  CategoryDto,
  CategorySliceDto,
  CreditCardDto,
  ExpensesAnalysisDto,
  InstitutionDto,
  MemberDto,
  TransactionDto,
} from '../../core/models';

interface CategoryGroup {
  key: string;
  categoryId: string | null;
  name: string;
  amount: number;
  sharePercent: number;
  children: CategorySliceDto[];
}

@Component({
  selector: 'app-expenses-page',
  imports: [CurrencyPipe, DatePipe, DecimalPipe, ReactiveFormsModule, RouterLink, ExpenseLabelRow],
  templateUrl: './expenses-page.html',
  styleUrl: './expenses-page.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ExpensesPage implements OnInit {
  private readonly api = inject(FinanceApiService);
  private readonly fb = inject(FormBuilder);
  private readonly router = inject(Router);

  readonly analysis = signal<ExpensesAnalysisDto | null>(null);
  readonly members = signal<MemberDto[]>([]);
  readonly institutions = signal<InstitutionDto[]>([]);
  readonly accounts = signal<AccountDto[]>([]);
  readonly cards = signal<CreditCardDto[]>([]);
  readonly categories = signal<CategoryDto[]>([]);
  readonly error = signal<string | null>(null);
  readonly expanded = signal<Record<string, boolean>>({});

  private readonly defaultPeriod = previousCalendarMonth();
  readonly years = Array.from({ length: 6 }, (_, index) => new Date().getFullYear() - index);
  readonly months = [
    { value: '01', label: 'Janeiro' },
    { value: '02', label: 'Fevereiro' },
    { value: '03', label: 'Março' },
    { value: '04', label: 'Abril' },
    { value: '05', label: 'Maio' },
    { value: '06', label: 'Junho' },
    { value: '07', label: 'Julho' },
    { value: '08', label: 'Agosto' },
    { value: '09', label: 'Setembro' },
    { value: '10', label: 'Outubro' },
    { value: '11', label: 'Novembro' },
    { value: '12', label: 'Dezembro' },
  ];

  readonly form = this.fb.nonNullable.group({
    month: [String(this.defaultPeriod.month).padStart(2, '0')],
    year: [String(this.defaultPeriod.year)],
    holderUserId: [''],
    institutionId: [''],
    accountId: [''],
    creditCardId: [''],
    categoryId: [''],
  });

  readonly groups = computed<CategoryGroup[]>(() => {
    const slices = this.analysis()?.byCategory ?? [];
    const categories = this.categories();
    const total = this.analysis()?.total ?? 0;
    const grouped = new Map<string, CategoryGroup>();

    for (const slice of slices) {
      const category = slice.categoryId ? categories.find((item) => item.id === slice.categoryId) : undefined;
      const parent = category?.parentId ? categories.find((item) => item.id === category.parentId) : undefined;
      const key = parent?.id ?? category?.id ?? 'none';
      const current = grouped.get(key) ?? {
        key,
        categoryId: parent?.id ?? category?.id ?? null,
        name: parent?.name ?? category?.name ?? slice.name,
        amount: 0,
        sharePercent: 0,
        children: [],
      };
      current.amount += slice.amount;
      if (parent) {
        current.children.push({
          ...slice,
          name: category?.name ?? slice.name,
        });
      } else if (category && slices.some((item) => categories.find((entry) => entry.id === item.categoryId)?.parentId === category.id)) {
        current.children.push({ ...slice, name: category.name });
      }
      grouped.set(key, current);
    }

    return [...grouped.values()]
      .map((group) => ({
        ...group,
        sharePercent: total === 0 ? 0 : Math.round((group.amount / total) * 1000) / 10,
        children: group.children.sort((left, right) => right.amount - left.amount),
      }))
      .sort((left, right) => right.amount - left.amount);
  });

  readonly maxGroupAmount = computed(() => Math.max(0, ...this.groups().map((group) => group.amount)));

  barWidth(amount: number): number {
    const max = this.maxGroupAmount();
    return max === 0 ? 0 : Math.round((amount / max) * 1000) / 10;
  }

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

  competenceMonth(): string {
    const value = this.form.getRawValue();
    return `${value.year}-${value.month}`;
  }

  categoryLabel(item: TransactionDto): string {
    if (!item.categoryId) {
      return 'Pendente';
    }

    return this.categories().find((category) => category.id === item.categoryId)?.displayName ?? item.categoryName ?? 'Pendente';
  }

  toggleGroup(group: CategoryGroup): void {
    if (group.children.length === 0) {
      this.openCategory(group.categoryId);
      return;
    }

    this.expanded.update((current) => ({ ...current, [group.key]: !current[group.key] }));
  }

  async reload(): Promise<void> {
    const value = this.form.getRawValue();
    try {
      this.analysis.set(
        await firstValueFrom(
          this.api.expenses(this.competenceMonth(), {
            holderUserId: value.holderUserId || undefined,
            institutionId: value.institutionId || undefined,
            accountId: value.accountId || undefined,
            creditCardId: value.creditCardId || undefined,
            categoryId: value.categoryId || undefined,
          }),
        ),
      );
      this.expanded.set({});
      this.error.set(null);
    } catch {
      this.error.set('Não foi possível carregar as despesas.');
    }
  }

  openCategory(categoryId: string | null): void {
    const value = this.form.getRawValue();
    void this.router.navigate(['/movimentacoes'], {
      queryParams: {
        competenceMonth: this.competenceMonth(),
        cashFlow: 'Expense',
        categoryId,
        holderUserId: value.holderUserId || null,
        institutionId: value.institutionId || null,
        accountId: value.accountId || null,
        creditCardId: value.creditCardId || null,
      },
    });
  }
}
