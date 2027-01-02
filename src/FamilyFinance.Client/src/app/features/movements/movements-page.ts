import { needsCategory } from '../../core/review';
import { CurrencyPipe, DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, inject, OnInit, signal } from '@angular/core';
import { FormBuilder, FormsModule, ReactiveFormsModule } from '@angular/forms';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { readApiError } from '../../core/api-error';
import { FinanceApiService } from '../../core/finance-api.service';
import { sortByLabel } from '../../core/sort-pt-br';
import { CategoryCreateModal } from '../../shared/category-create-modal';
import { KindEditModal } from '../../shared/kind-edit-modal';
import { SimilarCategoryModal } from '../../shared/similar-category-modal';
import { ExpenseLabelModal } from '../../shared/expense-label-modal';
import { ExpenseLabelRow } from '../../shared/expense-label-row';
import {
  AccountDto,
  CategoryDto,
  CreditCardDto,
  ExpenseLabelDto,
  InstitutionDto,
  MemberDto,
  SimilarTransactionsDto,
  TransactionDto,
  TransactionKind,
  TransactionTraceDto,
} from '../../core/models';

@Component({
  selector: 'app-movements-page',
  imports: [CurrencyPipe, DatePipe, FormsModule, ReactiveFormsModule, RouterLink, CategoryCreateModal, KindEditModal, SimilarCategoryModal, ExpenseLabelRow, ExpenseLabelModal],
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
  readonly labels = signal<ExpenseLabelDto[]>([]);
  readonly labelModalItem = signal<TransactionDto | null>(null);
  readonly accounts = signal<AccountDto[]>([]);
  readonly cards = signal<CreditCardDto[]>([]);
  readonly institutions = signal<InstitutionDto[]>([]);
  readonly members = signal<MemberDto[]>([]);
  readonly trace = signal<TransactionTraceDto | null>(null);
  readonly error = signal<string | null>(null);
  readonly saving = signal(false);
  readonly showManualForm = signal(false);
  readonly selected = signal<Record<string, string>>({});
  readonly createRule = signal<Record<string, boolean>>({});
  readonly categoryModalRow = signal<string | null>(null);
  readonly kindModalItem = signal<TransactionDto | null>(null);
  readonly similarPrompt = signal<{ item: TransactionDto; categoryId: string; similar: SimilarTransactionsDto } | null>(null);
  readonly originOptions = computed(() =>
    sortByLabel(
      [
        ...this.accounts().map((account) => ({ value: `account:${account.id}`, label: account.name })),
        ...this.cards().map((card) => ({ value: `card:${card.id}`, label: card.name })),
      ],
      (item) => item.label,
    ),
  );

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

  readonly manualForm = this.fb.nonNullable.group({
    transactionDate: [this.today()],
    amount: [0],
    origin: [''],
    description: [''],
    categoryId: [''],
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

    const [categories, accounts, cards, institutions, members, labels] = await Promise.all([
      firstValueFrom(this.api.categories()),
      firstValueFrom(this.api.accounts()),
      firstValueFrom(this.api.creditCards()),
      firstValueFrom(this.api.institutions()),
      firstValueFrom(this.api.members()),
      firstValueFrom(this.api.expenseLabels()),
    ]);
    this.categories.set(categories);
    this.labels.set(labels);
    this.accounts.set(accounts);
    this.cards.set(cards);
    this.institutions.set(institutions);
    this.members.set(members);
    await this.reload();
  }

  async reload(): Promise<void> {
    const value = this.form.getRawValue();
    const request = ++this.request;
    try {
      const result = await firstValueFrom(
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
      );
      if (request !== this.request) return;
      this.transactions.set(result);
      this.applied.set(value);
      this.filtersOpen.set(false);
      this.editing.set(null);
      this.error.set(null);
    } catch (err) {
      if (request !== this.request) return;
      this.error.set(readApiError(err, 'Não foi possível carregar as movimentações.'));
    }
  }

  openCategoryModal(transactionId: string): void {
    this.categoryModalRow.set(transactionId);
  }

  closeCategoryModal(): void {
    this.categoryModalRow.set(null);
  }

  kindLabel(kind: TransactionKind): string {
    return this.kinds.find((item) => item.value === kind)?.label ?? kind;
  }

  openKindModal(item: TransactionDto): void {
    this.kindModalItem.set(item);
  }

  closeKindModal(): void {
    this.kindModalItem.set(null);
  }

  openLabelModal(item: TransactionDto): void {
    this.labelModalItem.set(item);
  }

  closeLabelModal(): void {
    this.labelModalItem.set(null);
  }

  onLabelsChanged(labels: ExpenseLabelDto[]): void {
    this.labels.set(labels);
  }

  async onLabelsAssigned(): Promise<void> {
    this.labelModalItem.set(null);
    await this.reload();
  }

  async onKindSaved(): Promise<void> {
    this.kindModalItem.set(null);
    await this.reload();
  }

  onCategoryCreated(category: CategoryDto): void {
    this.categories.update((current) => sortByLabel([...current, category], (item) => item.displayName));
    const transactionId = this.categoryModalRow();
    this.categoryModalRow.set(null);
    if (transactionId) {
      this.chooseCategory(transactionId, category.id);
    }
  }

  cancelSimilarPrompt(): void {
    const prompt = this.similarPrompt();
    this.similarPrompt.set(null);
    if (!prompt) {
      return;
    }

    this.selected.update((current) => ({ ...current, [prompt.item.id]: prompt.item.categoryId || '' }));
  }

  async applySimilarChoice(applyToSimilar: boolean): Promise<void> {
    const prompt = this.similarPrompt();
    this.similarPrompt.set(null);
    if (!prompt) {
      return;
    }

    await this.persistCategory(prompt.item, prompt.categoryId, applyToSimilar);
  }

  async saveCategory(item: TransactionDto, checkSimilar = true): Promise<void> {
    const categoryId = this.selected()[item.id] || item.categoryId;
    if (!categoryId) {
      this.error.set('Escolha uma categoria antes de salvar.');
      return;
    }

    if (checkSimilar && item.categoryId && item.categoryId !== categoryId) {
      this.saving.set(true);
      try {
        const similar = await firstValueFrom(this.api.similarTransactions(item.id));
        if (similar.openCount > 0) {
          this.similarPrompt.set({ item, categoryId, similar });
          this.error.set(null);
          return;
        }
      } catch (err) {
        this.error.set(readApiError(err, 'Não foi possível ver os lançamentos semelhantes.'));
        this.selected.update((current) => ({ ...current, [item.id]: item.categoryId || '' }));
        return;
      } finally {
        this.saving.set(false);
      }
    }

    await this.persistCategory(item, categoryId, false);
  }

  private async persistCategory(item: TransactionDto, categoryId: string, applyToSimilar: boolean): Promise<void> {
    this.saving.set(true);
    try {
      await firstValueFrom(this.api.assignTransactionCategory(item.id, categoryId, !!this.createRule()[item.id], applyToSimilar));
      await this.reload();
      this.error.set(null);
    } catch (err) {
      this.error.set(readApiError(err, 'Não foi possível categorizar o lançamento.'));
      this.selected.update((current) => ({ ...current, [item.id]: item.categoryId || '' }));
    } finally {
      this.saving.set(false);
    }
  }

  private endOfMonth(month: string): string {
    const [year, number] = month.split('-').map(Number);
    return month + '-' + new Date(year, number, 0).getDate();
  }

  readonly periodMonth = computed(() => {
    const {from, to} = this.applied();
    const month = from.slice(0, 7);
    return from.endsWith('-01') && to === this.endOfMonth(month) ? month : '';
  });

  setMonth(month: string): void {
    this.form.patchValue({
      from: month ? month + '-01' : '',
      to: month ? this.endOfMonth(month) : '',
    });
    void this.reload();
  }

  readonly shortDate = computed(() => {
    const {from, to} = this.applied();
    return !!from && !!to && from.slice(0, 4) === to.slice(0, 4);
  });

  readonly needsCategory = needsCategory;
  readonly details = signal<TransactionDto | null>(null);
  readonly traceError = signal('');
  readonly editing = signal<string | null>(null);
  readonly filtersOpen = signal(false);
  readonly applied = signal(this.form.getRawValue());
  private request = 0;

  readonly chips = computed(() => {
    const v = this.applied();
    const names: Partial<Record<keyof typeof v, string>> = {
      from: 'De', to: 'Até', search: 'Busca', competenceMonth: 'Competência',
      competenceFrom: 'Competência de', competenceTo: 'Competência até',
      holderUserId: 'Titular', institutionId: 'Instituição', accountId: 'Conta',
      creditCardId: 'Cartão', categoryId: 'Categoria', kind: 'Natureza', cashFlow: 'Fluxo',
      pendingOnly: 'Só pendências',
    };
    const values: Partial<Record<keyof typeof v, string | undefined>> = {
      holderUserId: this.members().find(x => x.userId === v.holderUserId)?.displayName,
      institutionId: this.institutions().find(x => x.id === v.institutionId)?.name,
      accountId: this.accounts().find(x => x.id === v.accountId)?.name,
      creditCardId: this.cards().find(x => x.id === v.creditCardId)?.name,
      categoryId: this.categories().find(x => x.id === v.categoryId)?.displayName,
      kind: this.kinds.find(x => x.value === v.kind)?.label,
      cashFlow: new Map([['Income','Receitas'],['Expense','Despesas'],['Contribution','Aportes']]).get(v.cashFlow),
    };
    return (Object.keys(names) as (keyof typeof v)[]).filter(k => v[k] && !(this.periodMonth() && (k === 'from' || k === 'to'))).map(key => ({
      key, text: key === 'pendingOnly' ? 'Só pendências' : names[key] + ' ' +
        (values[key] ?? (key === 'from' || key === 'to' ? String(v[key]).split('-').reverse().join('/') : v[key])),
    }));
  });

  removeFilter(key?: keyof typeof this.form.controls): void {
    if (key) this.form.controls[key].reset();
    else this.form.reset();
    void this.reload();
  }

  chooseCategory(id: string, value: string): void {
    this.selected.set({ [id]: value });
  }

  toggleRule(id: string, value: boolean): void {
    this.createRule.set({ [id]: value });
  }

  editCategory(item: TransactionDto): void {
    this.editing.set(item.id);
    this.selected.set({ [item.id]: item.categoryId ?? '' });
    this.createRule.set({});
  }

  async showTrace(item: TransactionDto, drawer: HTMLDialogElement): Promise<void> {
    this.details.set(item);
    this.trace.set(null);
    this.traceError.set('');
    drawer.showModal();
    drawer.scrollTop = 0;
    try {
      const trace = await firstValueFrom(this.api.transactionTrace(item.id));
      if (this.details() === item) this.trace.set(trace);
    } catch {
      if (this.details() === item) this.traceError.set('Não foi possível carregar a rastreabilidade.');
    }
  }

  toggleManualForm(): void {
    this.showManualForm.update((value) => !value);
  }

  async saveManualExpense(): Promise<void> {
    const value = this.manualForm.getRawValue();
    const amount = Number(value.amount);
    if (!value.transactionDate || !value.origin || !value.description.trim() || !(amount > 0)) {
      this.error.set('Informe data, valor, origem e descrição da despesa.');
      return;
    }

    this.saving.set(true);
    try {
      await firstValueFrom(
        this.api.createManualExpense({
          transactionDate: value.transactionDate,
          amount,
          accountId: value.origin.startsWith('account:') ? value.origin.slice(8) : null,
          creditCardId: value.origin.startsWith('card:') ? value.origin.slice(5) : null,
          description: value.description.trim(),
          categoryId: value.categoryId || null,
        }),
      );
      this.manualForm.reset({
        transactionDate: this.today(),
        amount: 0,
        origin: '',
        description: '',
        categoryId: '',
      });
      this.showManualForm.set(false);
      await this.reload();
      this.error.set(null);
    } catch (err) {
      this.error.set(readApiError(err, 'Não foi possível salvar a despesa.'));
    } finally {
      this.saving.set(false);
    }
  }

  async deleteManual(item: TransactionDto): Promise<void> {
    this.saving.set(true);
    try {
      await firstValueFrom(this.api.deleteManualExpense(item.id));
      await this.reload();
      this.error.set(null);
    } catch (err) {
      this.error.set(readApiError(err, 'Não foi possível desfazer a despesa manual.'));
    } finally {
      this.saving.set(false);
    }
  }

  private today(): string {
    const now = new Date();
    return `${now.getFullYear()}-${String(now.getMonth() + 1).padStart(2, '0')}-${String(now.getDate()).padStart(2, '0')}`;
  }
}
