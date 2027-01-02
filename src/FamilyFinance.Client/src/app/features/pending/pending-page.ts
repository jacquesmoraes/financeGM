import { CurrencyPipe, DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, inject, OnInit, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { firstValueFrom } from 'rxjs';
import { readApiError } from '../../core/api-error';
import { FinanceApiService } from '../../core/finance-api.service';
import { CategoryDto, SimilarTransactionsDto, TransactionDto, TransactionKind } from '../../core/models';
import { needsCategory, needsReview } from '../../core/review';
import { sortByLabel } from '../../core/sort-pt-br';
import { CategoryCreateModal } from '../../shared/category-create-modal';
import { ExpenseLabelRow } from '../../shared/expense-label-row';
import { SimilarCategoryModal } from '../../shared/similar-category-modal';

@Component({
  selector: 'app-pending-page',
  imports: [CurrencyPipe, DatePipe, FormsModule, CategoryCreateModal, SimilarCategoryModal, ExpenseLabelRow],
  templateUrl: './pending-page.html',
  styleUrl: './pending-page.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class PendingPage implements OnInit {
  private readonly api = inject(FinanceApiService);
  readonly transactions = signal<TransactionDto[]>([]);
  readonly categories = signal<CategoryDto[]>([]);
  readonly error = signal<string | null>(null);
  readonly saving = signal(false);
  readonly selected = signal<Record<string, string>>({});
  readonly selectedKind = signal<Record<string, TransactionKind>>({});
  readonly createRule = signal<Record<string, boolean>>({});
  readonly categoryModalRow = signal<string | null>(null);
  readonly similarPrompt = signal<{ item: TransactionDto; categoryId: string; similar: SimilarTransactionsDto } | null>(null);
  readonly kinds: { value: TransactionKind; label: string }[] = [
    { value: 'Income', label: 'Receita' },
    { value: 'Expense', label: 'Despesa' },
    { value: 'Transfer', label: 'Transferência' },
    { value: 'InvoicePayment', label: 'Pagamento de fatura' },
    { value: 'Investment', label: 'Investimento' },
    { value: 'Refund', label: 'Estorno' },
    { value: 'Fee', label: 'Tarifa' },
    { value: 'Other', label: 'Outro' },
  ];

  async ngOnInit(): Promise<void> {
    await this.reload();
  }

  kindOf(item: TransactionDto): TransactionKind {
    return this.selectedKind()[item.id] ?? item.kind;
  }

  kindLabel(kind: TransactionKind): string {
    return this.kinds.find((item) => item.value === kind)?.label ?? kind;
  }

  categoryRequired(item: TransactionDto): boolean {
    return needsCategory(this.kindOf(item));
  }

  openCategoryModal(transactionId: string): void {
    this.categoryModalRow.set(transactionId);
  }

  closeCategoryModal(): void {
    this.categoryModalRow.set(null);
  }

  async onCategoryCreated(category: CategoryDto): Promise<void> {
    this.categories.update((current) => sortByLabel([...current, category], (item) => item.displayName));
    const transactionId = this.categoryModalRow();
    this.categoryModalRow.set(null);
    if (transactionId) {
      await this.setCategory(transactionId, category.id);
    }
  }

  async setCategory(id: string, categoryId: string): Promise<void> {
    this.selected.update((current) => ({ ...current, [id]: categoryId }));
    const item = this.transactions().find((transaction) => transaction.id === id);
    if (!item || !categoryId) {
      return;
    }

    await this.confirm(item);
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

    await this.confirm(prompt.item, applyToSimilar, false);
  }

  async setKind(id: string, kind: TransactionKind): Promise<void> {
    this.selectedKind.update((current) => ({ ...current, [id]: kind }));
    const item = this.transactions().find((transaction) => transaction.id === id);
    if (!item) {
      return;
    }

    await this.saveKind(item);
  }

  async setCreateRule(id: string, value: boolean): Promise<void> {
    this.createRule.update((current) => ({ ...current, [id]: value }));
    if (!value) {
      return;
    }

    const item = this.transactions().find((transaction) => transaction.id === id);
    const categoryId = this.selected()[id] || item?.categoryId;
    if (!item || !categoryId) {
      return;
    }

    await this.confirm(item);
  }

  async saveKind(item: TransactionDto): Promise<void> {
    this.saving.set(true);
    try {
      await firstValueFrom(this.api.assignTransactionKind(item.id, this.kindOf(item)));
      await this.reload();
      this.error.set(null);
    } catch (err) {
      this.error.set(readApiError(err, 'Não foi possível atualizar a natureza.'));
    } finally {
      this.saving.set(false);
    }
  }

  async confirm(item: TransactionDto, applyToSimilar = false, checkSimilar = true): Promise<void> {
    const categoryId = this.selected()[item.id] || item.categoryId;
    if (this.categoryRequired(item) && !categoryId) {
      this.error.set('Escolha uma categoria antes de confirmar.');
      return;
    }

    if (checkSimilar && categoryId) {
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
        return;
      } finally {
        this.saving.set(false);
      }
    }

    this.saving.set(true);
    try {
      if (this.kindOf(item) !== item.kind) {
        await firstValueFrom(this.api.assignTransactionKind(item.id, this.kindOf(item)));
      }
      if (categoryId) {
        await firstValueFrom(this.api.assignTransactionCategory(item.id, categoryId, !!this.createRule()[item.id], applyToSimilar));
      } else if (!this.categoryRequired(item) && this.kindOf(item) === 'Income' && item.reviewStatus === 'Pending') {
        await firstValueFrom(this.api.assignTransactionKind(item.id, 'Income'));
      }
      await this.reload();
      this.error.set(null);
    } catch (err) {
      this.error.set(readApiError(err, 'Não foi possível categorizar o lançamento.'));
    } finally {
      this.saving.set(false);
    }
  }

  private async reload(): Promise<void> {
    const [transactions, categories] = await Promise.all([
      firstValueFrom(this.api.transactions()),
      firstValueFrom(this.api.categories()),
    ]);
    this.transactions.set(transactions.filter(needsReview));
    this.categories.set(categories.filter((item) => item.isActive));
  }
}
