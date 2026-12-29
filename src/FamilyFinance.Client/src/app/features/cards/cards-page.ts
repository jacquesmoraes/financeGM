import { CurrencyPipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, inject, OnInit, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { FinanceApiService } from '../../core/finance-api.service';
import { CreditCardDto } from '../../core/models';

@Component({
  selector: 'app-cards-page',
  imports: [RouterLink, CurrencyPipe],
  templateUrl: './cards-page.html',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class CardsPage implements OnInit {
  private readonly api = inject(FinanceApiService);
  readonly cards = signal<CreditCardDto[]>([]);

  async ngOnInit(): Promise<void> {
    this.cards.set(await firstValueFrom(this.api.creditCards()));
  }
}
