import { CurrencyPipe, DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, inject, OnInit, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { firstValueFrom } from 'rxjs';
import { readApiError } from '../../core/api-error';
import { FinanceApiService } from '../../core/finance-api.service';
import { CategoryDto, TransactionDto } from '../../core/models';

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
  readonly createRule = signal<Record<string, boolean>>({});

  async ngOnInit(): Promise<void> {
    await this.reload();
  }

  setCategory(id: string, categoryId: string): void {
    this.selected.update((current) => ({ ...current, [id]: categoryId }));
  }

  setCreateRule(id: string, value: boolean): void {
    this.createRule.update((current) => ({ ...current, [id]: value }));
  }

  async confirm(item: TransactionDto): Promise<void> {
    const categoryId = this.selected()[item.id] || item.categoryId;
    if (!categoryId) {
      this.error.set('Escolha uma categoria antes de confirmar.');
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

  private async reload(): Promise<void> {
    const [transactions, categories] = await Promise.all([
      firstValueFrom(this.api.transactions({ pendingOnly: true })),
      firstValueFrom(this.api.categories()),
    ]);
    this.transactions.set(transactions);
    this.categories.set(categories);
  }
}
