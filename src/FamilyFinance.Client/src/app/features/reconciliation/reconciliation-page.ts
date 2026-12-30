import { CurrencyPipe, DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, inject, OnInit, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { firstValueFrom } from 'rxjs';
import { readApiError } from '../../core/api-error';
import { FinanceApiService } from '../../core/finance-api.service';
import { ReconciliationDto, ReconciliationKind, TransactionDto } from '../../core/models';

@Component({
  selector: 'app-reconciliation-page',
  imports: [CurrencyPipe, DatePipe, FormsModule],
  templateUrl: './reconciliation-page.html',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ReconciliationPage implements OnInit {
  private readonly api = inject(FinanceApiService);
  readonly items = signal<ReconciliationDto[]>([]);
  readonly transactions = signal<TransactionDto[]>([]);
  readonly error = signal<string | null>(null);
  readonly busy = signal(false);
  readonly leftId = signal('');
  readonly rightId = signal('');
  readonly manualKind = signal<ReconciliationKind>('InternalTransfer');
  readonly manualAmount = signal<number | null>(null);

  async ngOnInit(): Promise<void> {
    await this.reload();
  }

  async suggest(): Promise<void> {
    this.busy.set(true);
    try {
      this.items.set(await firstValueFrom(this.api.suggestReconciliations()));
      this.error.set(null);
    } catch (err) {
      this.error.set(readApiError(err, 'Não foi possível sugerir conciliações.'));
    } finally {
      this.busy.set(false);
    }
  }

  async confirm(item: ReconciliationDto): Promise<void> {
    await this.update(item.id, 'confirm');
  }

  async reject(item: ReconciliationDto): Promise<void> {
    await this.update(item.id, 'reject');
  }

  async undo(item: ReconciliationDto): Promise<void> {
    await this.update(item.id, 'undo');
  }

  async linkManual(): Promise<void> {
    if (!this.leftId() || !this.rightId()) {
      this.error.set('Escolha os dois lançamentos.');
      return;
    }

    this.busy.set(true);
    try {
      await firstValueFrom(this.api.linkReconciliation(
        this.leftId(),
        this.rightId(),
        this.manualKind(),
        this.manualAmount() ?? undefined,
      ));
      this.leftId.set('');
      this.rightId.set('');
      this.manualAmount.set(null);
      await this.reload();
      this.error.set(null);
    } catch (err) {
      this.error.set(readApiError(err, 'Não foi possível vincular os lançamentos.'));
    } finally {
      this.busy.set(false);
    }
  }

  kindLabel(kind: ReconciliationDto['kind']): string {
    return kind === 'InvoicePayment' ? 'Pagamento de fatura' : 'Transferência interna';
  }

  statusLabel(status: ReconciliationDto['status']): string {
    return {
      Suggested: 'Sugerida',
      Confirmed: 'Confirmada',
      Rejected: 'Rejeitada',
      Undone: 'Desfeita',
      Invalidated: 'Invalidada',
    }[status];
  }

  sideLabel(item: ReconciliationDto, side: 'left' | 'right'): string {
    const institution = side === 'left' ? item.leftInstitutionName : item.rightInstitutionName;
    const account = side === 'left' ? item.leftAccountName : item.rightAccountName;
    const card = side === 'left' ? item.leftCardName : item.rightCardName;
    return [institution, account, card].filter(Boolean).join(' · ');
  }

  transactionLabel(item: TransactionDto): string {
    const origin = item.accountName || item.creditCardName || 'Sem origem';
    return `${item.transactionDate} · ${origin} · ${item.originalDescription}`;
  }

  private async update(id: string, action: 'confirm' | 'reject' | 'undo'): Promise<void> {
    this.busy.set(true);
    try {
      if (action === 'confirm') {
        await firstValueFrom(this.api.confirmReconciliation(id));
      } else if (action === 'reject') {
        await firstValueFrom(this.api.rejectReconciliation(id));
      } else {
        await firstValueFrom(this.api.undoReconciliation(id));
      }
      await this.reload();
      this.error.set(null);
    } catch (err) {
      this.error.set(readApiError(err, 'Não foi possível atualizar a conciliação.'));
    } finally {
      this.busy.set(false);
    }
  }

  private async reload(): Promise<void> {
    const [items, transactions] = await Promise.all([
      firstValueFrom(this.api.reconciliations()),
      firstValueFrom(this.api.transactions()),
    ]);
    this.items.set(items);
    this.transactions.set(transactions);
  }
}
