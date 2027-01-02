import { CurrencyPipe, DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, inject, OnInit, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { readApiError } from '../../core/api-error';
import { FinanceApiService } from '../../core/finance-api.service';
import { CardOverviewDto, CreditCardDto, CreditCardInvoiceDto } from '../../core/models';
import { ExpenseLabelRow } from '../../shared/expense-label-row';

@Component({
  selector: 'app-cards-page',
  imports: [RouterLink, CurrencyPipe, DatePipe, ExpenseLabelRow],
  templateUrl: './cards-page.html',
  styleUrl: './cards-page.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class CardsPage implements OnInit {
  private readonly api = inject(FinanceApiService);
  readonly cards = signal<CardOverviewDto[]>([]);
  readonly invoice = signal<CreditCardInvoiceDto | null>(null);
  readonly error = signal<string | null>(null);

  async ngOnInit(): Promise<void> {
    await this.reload();
  }

  async openInvoice(id: string): Promise<void> {
    try {
      this.invoice.set(await firstValueFrom(this.api.cardInvoice(id)));
      this.error.set(null);
    } catch (err) {
      this.error.set(readApiError(err, 'Não foi possível abrir a fatura.'));
    }
  }

  statusLabel(status: string): string {
    switch (status) {
      case 'Paid':
        return 'Paga';
      case 'Closed':
        return 'Fechada';
      case 'PartiallyPaid':
        return 'Parcialmente paga';
      case 'Overdue':
        return 'Vencida';
      default:
        return 'Aberta';
    }
  }

  maskedNumber(card: CreditCardDto): string {
    return card.lastFourDigits ? `•••• •••• •••• ${card.lastFourDigits}` : '•••• •••• •••• ••••';
  }

  utilizationPercent(item: CardOverviewDto): number | null {
    if (item.contractedLimit === null || item.contractedLimit <= 0 || item.estimatedUsedLimit === null) {
      return null;
    }

    return (item.estimatedUsedLimit / item.contractedLimit) * 100;
  }

  utilizationWidth(item: CardOverviewDto): number {
    const percent = this.utilizationPercent(item);
    if (percent === null) {
      return 0;
    }

    return Math.min(100, Math.max(0, percent));
  }

  utilizationLabel(item: CardOverviewDto): string {
    const percent = this.utilizationPercent(item);
    if (percent === null) {
      return 'Sem limite informado';
    }

    const rounded = percent >= 10 || percent === 0 ? Math.round(percent) : Math.round(percent * 10) / 10;
    return `${rounded}%`;
  }

  private async reload(): Promise<void> {
    try {
      this.cards.set(await firstValueFrom(this.api.cardOverviews()));
      this.error.set(null);
    } catch (err) {
      this.error.set(readApiError(err, 'Não foi possível carregar os cartões.'));
    }
  }
}
