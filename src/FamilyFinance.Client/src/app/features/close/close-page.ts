import { CurrencyPipe, DatePipe, DecimalPipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, HostListener, inject, OnInit, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { readApiError } from '../../core/api-error';
import { FinanceApiService } from '../../core/finance-api.service';
import { ExpectedDocumentDto, MonthlyCloseDto } from '../../core/models';
import { ExpenseLabelRow } from '../../shared/expense-label-row';
import { canSaveLoadedCompetence } from '../../core/period-guards';

@Component({
  selector: 'app-close-page',
  imports: [CurrencyPipe, DatePipe, DecimalPipe, ReactiveFormsModule, RouterLink, ExpenseLabelRow],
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
  readonly coverageItem = signal<ExpectedDocumentDto | null>(null);
  readonly coverageRevertItem = signal<ExpectedDocumentDto | null>(null);

  readonly form = this.fb.nonNullable.group({
    competenceMonth: [this.currentMonth()],
  });

  readonly coverageForm = this.fb.nonNullable.group({
    reason: ['', [Validators.required, Validators.maxLength(400)]],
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

  confirmCoverage(item: ExpectedDocumentDto): void {
    const loaded = this.loadedMonth();
    if (!loaded) {
      return;
    }

    this.coverageForm.reset({ reason: '' });
    this.coverageItem.set(item);
  }

  cancelCoverage(): void {
    if (this.saving()) {
      return;
    }

    this.coverageItem.set(null);
    this.coverageForm.reset({ reason: '' });
  }

  confirmRevertCoverage(item: ExpectedDocumentDto): void {
    const loaded = this.loadedMonth();
    if (!loaded) {
      return;
    }

    this.coverageRevertItem.set(item);
  }

  cancelRevertCoverage(): void {
    if (this.saving()) {
      return;
    }

    this.coverageRevertItem.set(null);
  }

  async submitRevertCoverage(): Promise<void> {
    const item = this.coverageRevertItem();
    const loaded = this.loadedMonth();
    if (!item || !loaded) {
      return;
    }

    await this.run(() => firstValueFrom(this.api.revertCoverage(loaded, {
      accountId: item.accountId,
      creditCardId: item.creditCardId,
      documentType: item.documentType,
    })));

    if (!this.error()) {
      this.coverageRevertItem.set(null);
    }
  }

  async submitCoverage(): Promise<void> {
    const item = this.coverageItem();
    const loaded = this.loadedMonth();
    if (!item || !loaded) {
      return;
    }

    const reason = this.coverageForm.controls.reason.value.trim();
    if (!reason) {
      this.coverageForm.controls.reason.setValue('');
      this.coverageForm.markAllAsTouched();
      return;
    }

    await this.run(() => firstValueFrom(this.api.confirmCoverage(loaded, {
      accountId: item.accountId,
      creditCardId: item.creditCardId,
      documentType: item.documentType,
      kind: item.documentType === 'CreditCardInvoice' ? 'InvoiceTotalException' : 'PeriodConfirmed',
      reason,
      importedDocumentId: item.importedDocumentId,
    })));

    if (!this.error()) {
      this.coverageItem.set(null);
      this.coverageForm.reset({ reason: '' });
    }
  }

  @HostListener('document:keydown.escape')
  onEscape(): void {
    if (this.coverageRevertItem()) {
      this.cancelRevertCoverage();
      return;
    }

    if (this.coverageItem()) {
      this.cancelCoverage();
    }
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
