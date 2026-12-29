import { CurrencyPipe, DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, inject, OnInit, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { FinanceApiService } from '../../core/finance-api.service';
import {
  AccountDto,
  CreditCardDto,
  FinancialDocumentType,
  ImportedDocumentDto,
  ImportPreviewDto,
  InstitutionDto,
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
  readonly error = signal<string | null>(null);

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
  });

  async ngOnInit(): Promise<void> {
    const id = this.route.snapshot.paramMap.get('id');
    if (!id) {
      await this.router.navigateByUrl('/importacoes');
      return;
    }

    const [preview, accounts, cards, institutions] = await Promise.all([
      firstValueFrom(this.api.importPreview(id)),
      firstValueFrom(this.api.accounts()),
      firstValueFrom(this.api.creditCards()),
      firstValueFrom(this.api.institutions()),
    ]);
    this.preview.set(preview);
    this.accounts.set(accounts);
    this.cards.set(cards);
    this.institutions.set(institutions);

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
    } catch {
      this.error.set('Não foi possível associar a conta ou o cartão.');
    }
  }

  async saveMapping(): Promise<void> {
    const preview = this.preview();
    if (!preview || this.mappingForm.invalid) {
      this.mappingForm.markAllAsTouched();
      return;
    }

    const value = this.mappingForm.getRawValue();
    try {
      this.preview.set(
        await firstValueFrom(
          this.api.mapImportCsv(preview.id, value.documentId, {
            dateColumn: value.dateColumn,
            descriptionColumn: value.descriptionColumn,
            amountColumn: value.amountColumn || null,
            debitColumn: null,
            creditColumn: null,
            externalIdColumn: null,
          }),
        ),
      );
      this.error.set(null);
    } catch {
      this.error.set('Não foi possível aplicar o mapeamento do CSV.');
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
      amountColumn: this.findHeader(document.csvHeaders, ['valor', 'amount', 'trnamt']) ?? document.csvHeaders[2] ?? '',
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

    this.preview.set(await firstValueFrom(this.api.updateImportRecord(preview.id, recordId, includeOnConfirm)));
  }

  async confirm(): Promise<void> {
    const preview = this.preview();
    if (!preview) {
      return;
    }

    try {
      this.preview.set(await firstValueFrom(this.api.confirmImport(preview.id)));
      this.error.set(null);
    } catch {
      this.error.set('A confirmação foi bloqueada. Resolva destino, mapeamento, OCR ou PDFs sem parser institucional.');
    }
  }

  async cancel(): Promise<void> {
    const preview = this.preview();
    if (!preview) {
      return;
    }

    this.preview.set(await firstValueFrom(this.api.cancelImport(preview.id)));
  }

  async reverse(): Promise<void> {
    const preview = this.preview();
    if (!preview) {
      return;
    }

    this.preview.set(await firstValueFrom(this.api.reverseImport(preview.id)));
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
