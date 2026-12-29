import { CurrencyPipe, DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, inject, OnInit, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { readApiError } from '../../core/api-error';
import { FinanceApiService } from '../../core/finance-api.service';
import {
  AccountDto,
  CreditCardDto,
  FinancialDocumentType,
  ImportedDocumentDto,
  ImportPreviewDto,
  InstitutionDto,
  CategoryDto,
} from '../../core/models';

@Component({
  selector: 'app-import-preview-page',
  imports: [ReactiveFormsModule, RouterLink, CurrencyPipe, DatePipe],
  templateUrl: './import-preview-page.html',
  styleUrl: './import-preview-page.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ImportPreviewPage implements OnInit {
  private readonly api = inject(FinanceApiService);
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  private readonly fb = inject(FormBuilder);

  readonly preview = signal<ImportPreviewDto | null>(null);
  readonly accounts = signal<AccountDto[]>([]);
  readonly cards = signal<CreditCardDto[]>([]);
  readonly institutions = signal<InstitutionDto[]>([]);
  readonly categories = signal<CategoryDto[]>([]);
  readonly error = signal<string | null>(null);
  readonly busy = signal(false);

  readonly targetForm = this.fb.nonNullable.group({
    documentId: ['', Validators.required],
    institutionId: [''],
    target: ['', Validators.required],
    documentType: ['BankStatement' as FinancialDocumentType, Validators.required],
  });

  readonly mappingForm = this.fb.nonNullable.group({
    documentId: ['', Validators.required],
    dateColumn: ['', Validators.required],
    descriptionColumn: ['', Validators.required],
    amountColumn: [''],
    debitColumn: [''],
    creditColumn: [''],
    externalIdColumn: [''],
  });

  async ngOnInit(): Promise<void> {
    const id = this.route.snapshot.paramMap.get('id');
    if (!id) {
      await this.router.navigateByUrl('/importacoes');
      return;
    }

    const [preview, accounts, cards, institutions, categories] = await Promise.all([
      firstValueFrom(this.api.importPreview(id)),
      firstValueFrom(this.api.accounts()),
      firstValueFrom(this.api.creditCards()),
      firstValueFrom(this.api.institutions()),
      firstValueFrom(this.api.categories()),
    ]);
    this.preview.set(preview);
    this.accounts.set(accounts);
    this.cards.set(cards);
    this.institutions.set(institutions);
    this.categories.set(categories);

    const pendingTarget = preview.documents.find((document) => document.requiresManualSelection);
    if (pendingTarget) {
      this.prepareTarget(pendingTarget);
    }

    const pendingMapping = preview.documents.find((document) => document.requiresCsvMapping);
    if (pendingMapping) {
      this.prepareMapping(pendingMapping);
    }
  }

  async saveTarget(): Promise<void> {
    const preview = this.preview();
    if (!preview || this.targetForm.invalid) {
      this.targetForm.markAllAsTouched();
      return;
    }

    const value = this.targetForm.getRawValue();
    this.busy.set(true);
    try {
      this.preview.set(
        await firstValueFrom(
          this.api.selectImportTarget(preview.id, value.documentId, {
            institutionId: value.institutionId || null,
            accountId: value.target.startsWith('account:') ? value.target.slice(8) : null,
            creditCardId: value.target.startsWith('card:') ? value.target.slice(5) : null,
            documentType: value.documentType,
          }),
        ),
      );
      this.error.set(null);
    } catch (err) {
      this.error.set(this.readError(err, 'Não foi possível associar a conta ou o cartão.'));
    } finally {
      this.busy.set(false);
    }
  }

  async saveMapping(): Promise<void> {
    const preview = this.preview();
    if (!preview || this.mappingForm.invalid) {
      this.mappingForm.markAllAsTouched();
      return;
    }

    const value = this.mappingForm.getRawValue();
    if (!value.amountColumn && !value.debitColumn && !value.creditColumn) {
      this.error.set('Informe a coluna de valor ou as colunas de débito e crédito.');
      return;
    }

    this.busy.set(true);
    try {
      this.preview.set(
        await firstValueFrom(
          this.api.mapImportCsv(preview.id, value.documentId, {
            dateColumn: value.dateColumn,
            descriptionColumn: value.descriptionColumn,
            amountColumn: value.amountColumn || null,
            debitColumn: value.debitColumn || null,
            creditColumn: value.creditColumn || null,
            externalIdColumn: value.externalIdColumn || null,
          }),
        ),
      );
      this.error.set(null);
    } catch (err) {
      this.error.set(this.readError(err, 'Não foi possível aplicar o mapeamento do CSV.'));
    } finally {
      this.busy.set(false);
    }
  }

  prepareTarget(document: ImportedDocumentDto): void {
    this.targetForm.patchValue({
      documentId: document.id,
      institutionId: document.institutionId ?? '',
      documentType: document.documentType === 'Unknown' ? 'BankStatement' : document.documentType,
    });
  }

  prepareMapping(document: ImportedDocumentDto): void {
    this.mappingForm.patchValue({
      documentId: document.id,
      dateColumn: this.findHeader(document.csvHeaders, ['data', 'date', 'dtposted']) ?? document.csvHeaders[0] ?? '',
      descriptionColumn: this.findHeader(document.csvHeaders, ['historico', 'descricao', 'description', 'memo', 'lancamento']) ?? document.csvHeaders[1] ?? '',
      amountColumn: this.findHeader(document.csvHeaders, ['valor', 'amount', 'trnamt']) ?? '',
      debitColumn: this.findHeader(document.csvHeaders, ['debito', 'debit', 'saida']) ?? '',
      creditColumn: this.findHeader(document.csvHeaders, ['credito', 'credit', 'entrada']) ?? '',
      externalIdColumn: this.findHeader(document.csvHeaders, ['fitid', 'documento', 'identificador', 'id']) ?? '',
    });
  }

  private findHeader(headers: string[], aliases: string[]): string | undefined {
    return headers.find((header) => aliases.includes(this.normalizeHeader(header)));
  }

  private normalizeHeader(header: string): string {
    return header
      .normalize('NFD')
      .replace(/\p{M}/gu, '')
      .toLowerCase()
      .replace(/[^a-z0-9]/g, '');
  }

  async toggle(recordId: string, includeOnConfirm: boolean): Promise<void> {
    const preview = this.preview();
    if (!preview || preview.status !== 'Preview') {
      return;
    }

    this.busy.set(true);
    try {
      this.preview.set(await firstValueFrom(this.api.updateImportRecord(preview.id, recordId, includeOnConfirm)));
      this.error.set(null);
    } catch (err) {
      this.error.set(this.readError(err, 'Não foi possível atualizar o lançamento.'));
    } finally {
      this.busy.set(false);
    }
  }

  async assignCategory(recordId: string, categoryId: string): Promise<void> {
    const preview = this.preview();
    if (!preview || preview.status !== 'Preview' || !categoryId) {
      return;
    }

    this.busy.set(true);
    try {
      this.preview.set(await firstValueFrom(this.api.assignImportRecordCategory(preview.id, recordId, categoryId)));
      this.error.set(null);
    } catch (err) {
      this.error.set(this.readError(err, 'Não foi possível atualizar a categoria.'));
    } finally {
      this.busy.set(false);
    }
  }

  categoryLabel(categoryId: string | null): string {
    return this.categories().find((item) => item.id === categoryId)?.displayName ?? 'Pendente';
  }

  async confirm(): Promise<void> {
    const preview = this.preview();
    if (!preview || preview.status !== 'Preview' || this.busy()) {
      return;
    }

    this.busy.set(true);
    try {
      this.preview.set(await firstValueFrom(this.api.confirmImport(preview.id)));
      this.error.set(null);
    } catch (err) {
      this.error.set(this.readError(err, 'A confirmação foi bloqueada. Resolva destino, mapeamento, OCR, divergência de saldo ou PDFs sem parser institucional.'));
    } finally {
      this.busy.set(false);
    }
  }

  async cancel(): Promise<void> {
    const preview = this.preview();
    if (!preview || preview.status !== 'Preview' || this.busy()) {
      return;
    }

    this.busy.set(true);
    try {
      this.preview.set(await firstValueFrom(this.api.cancelImport(preview.id)));
      this.error.set(null);
    } catch (err) {
      this.error.set(this.readError(err, 'Não foi possível cancelar a prévia.'));
    } finally {
      this.busy.set(false);
    }
  }

  async reverse(): Promise<void> {
    const preview = this.preview();
    if (!preview || preview.status !== 'Confirmed' || this.busy()) {
      return;
    }

    this.busy.set(true);
    try {
      this.preview.set(await firstValueFrom(this.api.reverseImport(preview.id)));
      this.error.set(null);
    } catch (err) {
      this.error.set(this.readError(err, 'Não foi possível reverter a importação.'));
    } finally {
      this.busy.set(false);
    }
  }

  private readError(err: unknown, fallback: string): string {
    return readApiError(err, fallback);
  }

  documentTypeLabel(type: FinancialDocumentType): string {
    return {
      Unknown: 'Tipo não identificado',
      BankStatement: 'Extrato',
      CreditCardInvoice: 'Fatura',
      InvestmentMovements: 'Movimentações de investimento',
      InvestmentPosition: 'Posição de investimentos',
    }[type];
  }

  recordStatusLabel(status: ImportPreviewDto['documents'][number]['records'][number]['status']): string {
    return {
      Ready: 'Pronto',
      DuplicateSuspect: 'Possível duplicidade',
      Invalid: 'Inválido',
      NeedsMapping: 'Precisa de mapeamento',
      Confirmed: 'Confirmado',
      Skipped: 'Ignorado',
    }[status];
  }
}
