import { CurrencyPipe, DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, inject, OnInit, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { FinanceApiService } from '../../core/finance-api.service';
import { TransactionDto, TransactionTraceDto } from '../../core/models';

@Component({
  selector: 'app-movements-page',
  imports: [CurrencyPipe, DatePipe, RouterLink],
  templateUrl: './movements-page.html',
  styleUrl: './movements-page.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class MovementsPage implements OnInit {
  private readonly api = inject(FinanceApiService);
  readonly transactions = signal<TransactionDto[]>([]);
  readonly trace = signal<TransactionTraceDto | null>(null);

  async ngOnInit(): Promise<void> {
    this.transactions.set(await firstValueFrom(this.api.transactions()));
  }

  async showTrace(item: TransactionDto): Promise<void> {
    this.trace.set(await firstValueFrom(this.api.transactionTrace(item.id)));
  }
}
