import { CurrencyPipe, DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, inject, OnInit, signal } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { readApiError } from '../../core/api-error';
import { FinanceApiService } from '../../core/finance-api.service';
import { ReconciliationDto } from '../../core/models';

@Component({
  selector: 'app-reconciliation-page',
  imports: [CurrencyPipe, DatePipe],
  templateUrl: './reconciliation-page.html',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ReconciliationPage implements OnInit {
  private readonly api = inject(FinanceApiService);
  readonly items = signal<ReconciliationDto[]>([]);
  readonly error = signal<string | null>(null);
  readonly busy = signal(false);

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
    await this.update(item.id, true);
  }

  async reject(item: ReconciliationDto): Promise<void> {
    await this.update(item.id, false);
  }

  kindLabel(kind: ReconciliationDto['kind']): string {
    return kind === 'InvoicePayment' ? 'Pagamento de fatura' : 'Transferência interna';
  }

  statusLabel(status: ReconciliationDto['status']): string {
    return { Suggested: 'Sugerida', Confirmed: 'Confirmada', Rejected: 'Rejeitada' }[status];
  }

  private async update(id: string, confirm: boolean): Promise<void> {
    this.busy.set(true);
    try {
      if (confirm) {
        await firstValueFrom(this.api.confirmReconciliation(id));
      } else {
        await firstValueFrom(this.api.rejectReconciliation(id));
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
    this.items.set(await firstValueFrom(this.api.reconciliations()));
  }
}
