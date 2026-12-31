import { DatePipe, DecimalPipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, inject, OnInit, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { readApiError } from '../../core/api-error';
import { FinanceApiService } from '../../core/finance-api.service';
import { ExpectedDocumentDto, MonthlyCloseDto } from '../../core/models';
import { canSaveLoadedCompetence } from '../../core/period-guards';

@Component({
  selector: 'app-close-page',
  imports: [DatePipe, DecimalPipe, ReactiveFormsModule, RouterLink],
  templateUrl: './close-page.html',
  styleUrl: './close-page.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ClosePage implements OnInit {
  private readonly api = inject(FinanceApiService);
  private readonly fb = inject(FormBuilder);
  private loadSeq = 0;

  readonly close = signal<MonthlyCloseDto | null>(null);
  readonly error = signal<string | null>(null);
  readonly saving = signal(false);

  readonly form = this.fb.nonNullable.group({
    competenceMonth: [this.currentMonth()],
  });

  async ngOnInit(): Promise<void> {
    await this.reload();
  }

  async reload(): Promise<void> {
    const seq = ++this.loadSeq;
    const competenceMonth = this.form.controls.competenceMonth.value;
    try {
      const overview = await firstValueFrom(this.api.monthlyClose(competenceMonth));
      if (seq !== this.loadSeq) {
        return;
      }

      this.close.set(overview);
      this.error.set(null);
    } catch (err) {
      if (seq !== this.loadSeq) {
        return;
      }

      this.close.set(null);
      this.error.set(readApiError(err, 'Não foi possível carregar o fechamento mensal.'));
    }
  }

  async closeMonth(): Promise<void> {
    const loaded = this.loadedMonth();
    if (!loaded) {
      return;
    }

    await this.run(() => firstValueFrom(this.api.closeMonth(loaded)));
  }

  async reopenMonth(): Promise<void> {
    const loaded = this.loadedMonth();
    if (!loaded) {
      return;
    }

    await this.run(() => firstValueFrom(this.api.reopenMonth(loaded)));
  }

  async confirmCoverage(item: ExpectedDocumentDto): Promise<void> {
    const loaded = this.loadedMonth();
    if (!loaded) {
      return;
    }

    const reason = window.prompt('Informe o motivo da confirmação de cobertura.');
    if (!reason?.trim()) {
      return;
    }

    await this.run(() => firstValueFrom(this.api.confirmCoverage(loaded, {
      accountId: item.accountId,
      creditCardId: item.creditCardId,
      documentType: item.documentType,
      kind: item.documentType === 'CreditCardInvoice' ? 'InvoiceTotalException' : 'PeriodConfirmed',
      reason: reason.trim(),
      importedDocumentId: item.importedDocumentId,
    })));
  }

  documentLabel(item: ExpectedDocumentDto): string {
    switch (item.documentType) {
      case 'CreditCardInvoice':
        return 'Fatura';
      case 'InvestmentMovements':
        return 'Movimentações';
      case 'InvestmentPosition':
        return 'Posição';
      default:
        return 'Extrato';
    }
  }

  private loadedMonth(): string | null {
    const loaded = this.close()?.competenceMonth;
    if (!canSaveLoadedCompetence(loaded, this.form.controls.competenceMonth.value)) {
      this.error.set('Carregue a competência selecionada antes de alterar o fechamento.');
      return null;
    }

    return loaded!;
  }

  private async run(action: () => Promise<MonthlyCloseDto>): Promise<void> {
    if (this.saving()) {
      return;
    }

    this.saving.set(true);
    try {
      this.close.set(await action());
      this.error.set(null);
    } catch (err) {
      this.error.set(readApiError(err, 'Não foi possível atualizar o fechamento.'));
    } finally {
      this.saving.set(false);
    }
  }

  private currentMonth(): string {
    const now = new Date();
    return `${now.getFullYear()}-${String(now.getMonth() + 1).padStart(2, '0')}`;
  }
}
