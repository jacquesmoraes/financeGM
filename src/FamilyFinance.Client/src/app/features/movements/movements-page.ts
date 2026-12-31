import { CurrencyPipe, DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, inject, OnInit, signal } from '@angular/core';
import { FormBuilder, FormsModule, ReactiveFormsModule } from '@angular/forms';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { readApiError } from '../../core/api-error';
import { FinanceApiService } from '../../core/finance-api.service';
import {
  AccountDto,
  CategoryDto,
  CreditCardDto,
  InstitutionDto,
  MemberDto,
  TransactionDto,
  TransactionKind,
  TransactionTraceDto,
} from '../../core/models';

@Component({
  selector: 'app-movements-page',
  imports: [CurrencyPipe, DatePipe, FormsModule, ReactiveFormsModule, RouterLink],
  templateUrl: './movements-page.html',
  styleUrl: './movements-page.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class MovementsPage implements OnInit {
  private readonly api = inject(FinanceApiService);
  private readonly fb = inject(FormBuilder);
  private readonly route = inject(ActivatedRoute);

  readonly transactions = signal<TransactionDto[]>([]);
  readonly categories = signal<CategoryDto[]>([]);
  readonly accounts = signal<AccountDto[]>([]);
  readonly cards = signal<CreditCardDto[]>([]);
  readonly institutions = signal<InstitutionDto[]>([]);
  readonly members = signal<MemberDto[]>([]);
  readonly trace = signal<TransactionTraceDto | null>(null);
  readonly error = signal<string | null>(null);
  readonly saving = signal(false);
  readonly selected = signal<Record<string, string>>({});
  readonly createRule = signal<Record<string, boolean>>({});

  readonly kinds: { value: TransactionKind | ''; label: string }[] = [
    { value: '', label: 'Todos' },
    { value: 'Income', label: 'Receita' },
    { value: 'Expense', label: 'Despesa' },
    { value: 'Fee', label: 'Tarifa' },
    { value: 'Refund', label: 'Estorno' },
    { value: 'Transfer', label: 'Transferência' },
    { value: 'InvoicePayment', label: 'Pagamento de fatura' },
    { value: 'Investment', label: 'Investimento' },
    { value: 'Other', label: 'Outro' },
  ];

  readonly form = this.fb.nonNullable.group({
    from: [''],
    to: [''],
    search: [''],
    holderUserId: [''],
    institutionId: [''],
    accountId: [''],
    creditCardId: [''],
    categoryId: [''],
    kind: [''],
    pendingOnly: [false],
    cashFlow: [''],
    competenceMonth: [''],
    competenceFrom: [''],
    competenceTo: [''],
  });

  async ngOnInit(): Promise<void> {
    const params = this.route.snapshot.queryParamMap;
    const now = new Date();
    const monthStart = `${now.getFullYear()}-${String(now.getMonth() + 1).padStart(2, '0')}-01`;
    const monthEndDate = new Date(now.getFullYear(), now.getMonth() + 1, 0);
    const monthEnd = `${monthEndDate.getFullYear()}-${String(monthEndDate.getMonth() + 1).padStart(2, '0')}-${String(monthEndDate.getDate()).padStart(2, '0')}`;
    const competenceMonth = params.get('competenceMonth') || '';
    const competenceFrom = params.get('competenceFrom') || '';
    const competenceTo = params.get('competenceTo') || '';
    const competenceRange = Boolean(competenceMonth || competenceFrom || competenceTo);
    this.form.patchValue({
      from: params.get('from') || (competenceRange ? '' : monthStart),
      to: params.get('to') || (competenceRange ? '' : monthEnd),
      competenceMonth,
      competenceFrom,
      competenceTo,
      search: params.get('search') || '',
      holderUserId: params.get('holderUserId') || '',
      institutionId: params.get('institutionId') || '',
      accountId: params.get('accountId') || '',
      creditCardId: params.get('creditCardId') || '',
      categoryId: params.get('categoryId') || '',
      kind: params.get('kind') || '',
      pendingOnly: params.get('pendingOnly') === 'true',
      cashFlow: params.get('cashFlow') || '',
    });

    const [categories, accounts, cards, institutions, members] = await Promise.all([
      firstValueFrom(this.api.categories()),
      firstValueFrom(this.api.accounts()),
      firstValueFrom(this.api.creditCards()),
      firstValueFrom(this.api.institutions()),
      firstValueFrom(this.api.members()),
    ]);
    this.categories.set(categories);
    this.accounts.set(accounts);
    this.cards.set(cards);
    this.institutions.set(institutions);
    this.members.set(members);
    await this.reload();
  }

  async reload(): Promise<void> {
    const value = this.form.getRawValue();
    try {
      this.transactions.set(
        await firstValueFrom(
          this.api.transactions({
            from: value.from || undefined,
            to: value.to || undefined,
            search: value.search || undefined,
            holderUserId: value.holderUserId || undefined,
            institutionId: value.institutionId || undefined,
            accountId: value.accountId || undefined,
            creditCardId: value.creditCardId || undefined,
            categoryId: value.categoryId || undefined,
            kind: (value.kind || undefined) as TransactionKind | undefined,
            pendingOnly: value.pendingOnly || undefined,
            cashFlow: value.cashFlow || undefined,
            competenceMonth: value.competenceMonth || undefined,
            competenceFrom: value.competenceFrom || undefined,
            competenceTo: value.competenceTo || undefined,
          }),
        ),
      );
      this.error.set(null);
    } catch (err) {
      this.error.set(readApiError(err, 'Não foi possível carregar as movimentações.'));
    }
  }

  setCategory(id: string, categoryId: string): void {
    this.selected.update((current) => ({ ...current, [id]: categoryId }));
  }

  setCreateRule(id: string, value: boolean): void {
    this.createRule.update((current) => ({ ...current, [id]: value }));
  }

  async saveCategory(item: TransactionDto): Promise<void> {
    const categoryId = this.selected()[item.id] || item.categoryId;
    if (!categoryId) {
      this.error.set('Escolha uma categoria antes de salvar.');
      return;
    }

    this.saving.set(true);
    try {
      await firstValueFrom(this.api.assignTransactionCategory(item.id, categoryId, !!this.createRule()[item.id]));
      await this.reload();
      this.error.set(null);
    } catch (err) {
      this.error.set(readApiError(err, 'Não foi possível categorizar o lançamento.'));
    } finally {
      this.saving.set(false);
    }
  }

  async showTrace(item: TransactionDto): Promise<void> {
    this.trace.set(await firstValueFrom(this.api.transactionTrace(item.id)));
  }
}
