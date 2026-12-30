import { CurrencyPipe, DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, inject, OnInit, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { firstValueFrom } from 'rxjs';
import { readApiError } from '../../core/api-error';
import { FinanceApiService } from '../../core/finance-api.service';
import { CategoryDto, TransactionDto, TransactionKind } from '../../core/models';

@Component({
  selector: 'app-pending-page',
  imports: [CurrencyPipe, DatePipe, FormsModule],
  templateUrl: './pending-page.html',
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

  setCategory(id: string, categoryId: string): void {
    this.selected.update((current) => ({ ...current, [id]: categoryId }));
  }

  setKind(id: string, kind: TransactionKind): void {
    this.selectedKind.update((current) => ({ ...current, [id]: kind }));
  }

  setCreateRule(id: string, value: boolean): void {
    this.createRule.update((current) => ({ ...current, [id]: value }));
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

  async confirm(item: TransactionDto): Promise<void> {
    const categoryId = this.selected()[item.id] || item.categoryId;
    if (!categoryId) {
      this.error.set('Escolha uma categoria antes de confirmar.');
      return;
    }

    this.saving.set(true);
    try {
      if (this.kindOf(item) !== item.kind) {
        await firstValueFrom(this.api.assignTransactionKind(item.id, this.kindOf(item)));
      }
      await firstValueFrom(this.api.assignTransactionCategory(item.id, categoryId, !!this.createRule()[item.id]));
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
      firstValueFrom(this.api.transactions({ pendingOnly: true })),
      firstValueFrom(this.api.categories()),
    ]);
    this.transactions.set(transactions);
    this.categories.set(categories.filter((item) => item.isActive));
  }
}
