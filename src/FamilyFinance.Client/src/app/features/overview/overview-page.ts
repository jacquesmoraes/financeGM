import { ChangeDetectionStrategy, Component, inject, OnInit, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { FinanceApiService } from '../../core/finance-api.service';

@Component({
  selector: 'app-overview-page',
  imports: [RouterLink],
  templateUrl: './overview-page.html',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class OverviewPage implements OnInit {
  private readonly api = inject(FinanceApiService);

  readonly accounts = signal(0);
  readonly cards = signal(0);
  readonly institutions = signal(0);
  readonly members = signal(0);
  readonly transactions = signal(0);

  async ngOnInit(): Promise<void> {
    const [accounts, cards, institutions, members, transactions] = await Promise.all([
      firstValueFrom(this.api.accounts()),
      firstValueFrom(this.api.creditCards()),
      firstValueFrom(this.api.institutions()),
      firstValueFrom(this.api.members()),
      firstValueFrom(this.api.transactions()),
    ]);

    this.accounts.set(accounts.length);
    this.cards.set(cards.length);
    this.institutions.set(institutions.length);
    this.members.set(members.length);
    this.transactions.set(transactions.length);
  }
}
