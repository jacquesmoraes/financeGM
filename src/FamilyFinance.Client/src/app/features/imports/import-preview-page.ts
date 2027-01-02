import { CurrencyPipe, DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, HostListener, inject, OnDestroy, OnInit, signal } from '@angular/core';
import { FormBuilder, FormGroup, ReactiveFormsModule, Validators } from '@angular/forms';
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
  PositionReplacementPreviewDto,
  TransactionKind,
} from '../../core/models';
import { needsCategory } from '../../core/review';
import { sortByLabel } from '../../core/sort-pt-br';
import { CategoryCreateModal } from '../../shared/category-create-modal';
import { ExpenseLabelRow } from '../../shared/expense-label-row';

interface ImportPreviewDraft {
  targets: Record<string, {
    institutionId: string;
    target: string;
    documentType: FinancialDocumentType;
    confirmInstitutionMismatch: boolean;
  }>;
  mappings: Record<string, {
    dateColumn: string;
    descriptionColumn: string;
    amountColumn: string;
    debitColumn: string;
    creditColumn: string;
    externalIdColumn: string;
    balanceColumn: string;
  }>;
}

@Component({
  selector: 'app-import-preview-page',
  imports: [ReactiveFormsModule, RouterLink, CurrencyPipe, DatePipe, CategoryCreateModal, ExpenseLabelRow],
  templateUrl: './import-preview-page.html',
  styleUrl: './import-preview-page.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ImportPreviewPage implements OnInit, OnDestroy {
  private readonly api = inject(FinanceApiService);
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  private readonly fb = inject(FormBuilder);
  private readonly targetForms = new Map<string, FormGroup>();
  private readonly mappingForms = new Map<string, FormGroup>();

  readonly preview = signal<ImportPreviewDto | null>(null);
  readonly accounts = signal<AccountDto[]>([]);
  readonly cards = signal<CreditCardDto[]>([]);
  readonly institutions = signal<InstitutionDto[]>([]);
  readonly categories = signal<CategoryDto[]>([]);
  readonly error = signal<string | null>(null);
  readonly busy = signal(false);
  readonly formTick = signal(0);
  readonly replacement = signal<PositionReplacementPreviewDto | null>(null);
  readonly replacePositions = signal(false);
  readonly documentTypes = signal<Record<string, FinancialDocumentType>>({});
  readonly categoryModalRow = signal<string | null>(null);
  readonly omitRecordId = signal<string | null>(null);
  readonly omitRecord = computed(() => {
    const recordId = this.omitRecordId();
    const preview = this.preview();
    if (!recordId || !preview) {
      return null;
    }

    return preview.documents.flatMap((document) => document.records).find((record) => record.id === recordId) ?? null;
  });
  readonly omitForm = this.fb.nonNullable.group({
    reason: ['', [Validators.required, Validators.maxLength(400)]],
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
    this.accounts.set(accounts);
    this.cards.set(cards);
    this.institutions.set(institutions);
    this.categories.set(categories);
    this.applyPreview(preview);
    this.restoreDraft(preview.id);
    await this.loadReplacement(preview.id);
  }

  ngOnDestroy(): void {
    this.persistDraft();
  }

  openCategoryModal(recordId: string): void {
    this.categoryModalRow.set(recordId);
  }

  closeCategoryModal(): void {
    this.categoryModalRow.set(null);
  }

  async onCategoryCreated(category: CategoryDto): Promise<void> {
    this.categories.update((current) => sortByLabel([...current, category], (item) => item.displayName));
    const recordId = this.categoryModalRow();
    this.categoryModalRow.set(null);
    if (recordId) {
      await this.assignCategory(recordId, category.id);
    }
  }

  targetForm(documentId: string): FormGroup {
    let form = this.targetForms.get(documentId);
    if (!form) {
      form = this.fb.nonNullable.group({
        institutionId: [''],
        target: ['', Validators.required],
        documentType: ['BankStatement' as FinancialDocumentType, Validators.required],
        confirmInstitutionMismatch: [false],
      });
      this.targetForms.set(documentId, form);
    }
    return form;
  }

  mappingForm(documentId: string): FormGroup {
    let form = this.mappingForms.get(documentId);
    if (!form) {
      form = this.fb.nonNullable.group({
        dateColumn: ['', Validators.required],
        descriptionColumn: ['', Validators.required],
        amountColumn: [''],
        debitColumn: [''],
        creditColumn: [''],
        externalIdColumn: [''],
        balanceColumn: [''],
      });
      this.mappingForms.set(documentId, form);
    }
    return form;
  }

  async saveTarget(document: ImportedDocumentDto): Promise<void> {
    const preview = this.preview();
    const form = this.targetForm(document.id);
    if (!preview || form.invalid) {
      form.markAllAsTouched();
      this.error.set(this.missingDestinationMessage(document));
      return;
    }

    const value = form.getRawValue() as {
      institutionId: string;
      target: string;
      documentType: FinancialDocumentType;
      confirmInstitutionMismatch: boolean;
    };
    this.busy.set(true);
    try {
      this.applyPreview(
        await firstValueFrom(
          this.api.selectImportTarget(preview.id, document.id, {
            institutionId: value.institutionId || null,
            accountId: value.target.startsWith('account:') ? value.target.slice(8) : null,
            creditCardId: value.target.startsWith('card:') ? value.target.slice(5) : null,
            documentType: value.documentType,
            confirmInstitutionMismatch: value.confirmInstitutionMismatch,
          }),
        ),
      );
      this.clearTargetDraft(document.id);
      this.error.set(null);
    } catch (err) {
      this.error.set(this.readError(err, 'Não foi possível associar a conta ou o cartão.'));
    } finally {
      this.busy.set(false);
    }
  }

  async saveMapping(document: ImportedDocumentDto): Promise<void> {
    const preview = this.preview();
    const form = this.mappingForm(document.id);
    if (!preview || form.invalid) {
      form.markAllAsTouched();
      return;
    }

    const value = form.getRawValue() as {
      dateColumn: string;
      descriptionColumn: string;
      amountColumn: string;
      debitColumn: string;
      creditColumn: string;
      externalIdColumn: string;
      balanceColumn: string;
    };
    if (!value.amountColumn && !value.debitColumn && !value.creditColumn) {
      this.error.set('Informe a coluna de valor ou as colunas de débito e crédito.');
      return;
    }

    this.busy.set(true);
    try {
      this.applyPreview(
        await firstValueFrom(
          this.api.mapImportCsv(preview.id, document.id, {
            dateColumn: value.dateColumn,
            descriptionColumn: value.descriptionColumn,
            amountColumn: value.amountColumn || null,
            debitColumn: value.debitColumn || null,
            creditColumn: value.creditColumn || null,
            externalIdColumn: value.externalIdColumn || null,
            balanceColumn: value.balanceColumn || null,
          }),
        ),
      );
      this.clearMappingDraft(document.id);
      this.error.set(null);
    } catch (err) {
      this.error.set(this.readError(err, 'Não foi possível aplicar o mapeamento das colunas.'));
    } finally {
      this.busy.set(false);
    }
  }

  onTargetFormChange(): void {
    this.formTick.update((value) => value + 1);
    this.persistDraft();
  }

  onMappingFormChange(): void {
    this.persistDraft();
  }

  onDocumentTypeChange(documentId: string): void {
    const form = this.targetForm(documentId);
    const type = form.controls['documentType'].value as FinancialDocumentType;
    const target = form.controls['target'].value as string;
    if (!this.isCompatibleTarget(type, target)) {
      form.controls['target'].setValue('');
    }
    this.documentTypes.update((current) => ({ ...current, [documentId]: type }));
    this.formTick.update((value) => value + 1);
    this.persistDraft();
  }

  accountsFor(document: ImportedDocumentDto): AccountDto[] {
    this.formTick();
    const type = this.selectedDocumentType(document.id);
    return this.accounts().filter((account) => this.isCompatibleAccount(type, account.kind));
  }

  cardsFor(document: ImportedDocumentDto): CreditCardDto[] {
    this.formTick();
    return this.selectedDocumentType(document.id) === 'CreditCardInvoice' ? this.cards() : [];
  }

  holderLabel(document: ImportedDocumentDto): string {
    if (document.creditCardId) {
      return this.cards().find((card) => card.id === document.creditCardId)?.holderDisplayName ?? 'Titular do cartão';
    }
    if (document.accountId) {
      return this.accounts().find((account) => account.id === document.accountId)?.ownerDisplayName ?? 'Conta conjunta ou sem titular individual';
    }
    return 'Selecione o destino para identificar o titular';
  }

  hasCompatibleDestination(document: ImportedDocumentDto): boolean {
    return this.accountsFor(document).length > 0 || this.cardsFor(document).length > 0;
  }

  missingDestinationMessage(document: ImportedDocumentDto): string {
    if (!this.hasCompatibleDestination(document)) {
      const type = this.selectedDocumentType(document.id);
      if (type === 'InvestmentPosition' || type === 'InvestmentMovements') {
        return 'Cadastre uma conta do tipo Investimentos em Configurações e depois associe esse destino. A instituição XP sozinha não substitui a conta.';
      }
      if (type === 'CreditCardInvoice') {
        return 'Cadastre o cartão em Configurações e depois associe esse destino.';
      }
      return 'Cadastre a conta corrente ou poupança em Configurações e depois associe esse destino.';
    }

    return 'Selecione a conta ou o cartão e clique em Associar destino antes de confirmar.';
  }

  destinationLabel(document: ImportedDocumentDto): string {
    if (document.creditCardId) {
      return this.cards().find((card) => card.id === document.creditCardId)?.name ?? 'Cartão selecionado';
    }
    if (document.accountId) {
      return this.accounts().find((account) => account.id === document.accountId)?.name ?? 'Conta selecionada';
    }
    return 'Destino pendente';
  }

  institutionMismatch(document: ImportedDocumentDto): boolean {
    this.formTick();
    const form = this.targetForm(document.id);
    this.formTick();
    const target = form.controls['target'].value as string;
    const detected = document.institutionId;
    if (!detected || !target) {
      return false;
    }
    if (target.startsWith('account:')) {
      return this.accounts().find((account) => account.id === target.slice(8))?.institutionId !== detected;
    }
    if (target.startsWith('card:')) {
      return this.cards().find((card) => card.id === target.slice(5))?.institutionId !== detected;
    }
    return false;
  }

  async toggle(event: Event, recordId: string, currentlyIncluded: boolean): Promise<void> {
    const preview = this.preview();
    const input = event.target as HTMLInputElement;
    if (!preview || preview.status !== 'Preview') {
      input.checked = currentlyIncluded;
      return;
    }

    if (currentlyIncluded) {
      input.checked = true;
      this.omitForm.reset({ reason: '' });
      this.omitRecordId.set(recordId);
      return;
    }

    await this.saveInclude(recordId, true, null);
  }

  @HostListener('document:keydown.escape')
  onEscape(): void {
    if (this.omitRecordId()) {
      this.cancelOmit();
    }
  }

  cancelOmit(): void {
    if (this.busy()) {
      return;
    }

    this.omitRecordId.set(null);
    this.omitForm.reset({ reason: '' });
  }

  async confirmOmit(): Promise<void> {
    const recordId = this.omitRecordId();
    const reason = this.omitForm.controls.reason.value.trim();
    if (!recordId) {
      return;
    }

    if (!reason) {
      this.omitForm.controls.reason.setValue('');
      this.omitForm.markAllAsTouched();
      return;
    }

    const saved = await this.saveInclude(recordId, false, reason);
    if (saved) {
      this.omitRecordId.set(null);
      this.omitForm.reset({ reason: '' });
    }
  }

  private async saveInclude(recordId: string, includeOnConfirm: boolean, omitReason: string | null): Promise<boolean> {
    const preview = this.preview();
    if (!preview || preview.status !== 'Preview') {
      return false;
    }

    this.busy.set(true);
    try {
      this.applyPreview(await firstValueFrom(this.api.updateImportRecord(preview.id, recordId, includeOnConfirm, false, omitReason)));
      this.error.set(null);
      return true;
    } catch (err) {
      this.error.set(this.readError(err, 'Não foi possível atualizar o lançamento.'));
      await this.reloadPreview(preview.id);
      return false;
    } finally {
      this.busy.set(false);
    }
  }

  matchedManualLabel(record: ImportPreviewDto['documents'][number]['records'][number]): string {
    return record.manualMatchCandidates.find((candidate) => candidate.id === record.matchedManualTransactionId)?.userNote
      || 'a despesa manual';
  }

  async acceptManualMatch(recordId: string, manualTransactionId: string): Promise<void> {
    const preview = this.preview();
    if (!preview || preview.status !== 'Preview') {
      return;
    }

    this.busy.set(true);
    try {
      this.applyPreview(await firstValueFrom(this.api.updateImportManualMatch(preview.id, recordId, true, manualTransactionId)));
      this.error.set(null);
    } catch (err) {
      this.error.set(this.readError(err, 'Não foi possível confirmar o vínculo com a despesa manual.'));
    } finally {
      this.busy.set(false);
    }
  }

  async rejectManualMatch(recordId: string): Promise<void> {
    const preview = this.preview();
    if (!preview || preview.status !== 'Preview') {
      return;
    }

    this.busy.set(true);
    try {
      this.applyPreview(await firstValueFrom(this.api.updateImportManualMatch(preview.id, recordId, false)));
      this.error.set(null);
    } catch (err) {
      this.error.set(this.readError(err, 'Não foi possível recusar o vínculo com a despesa manual.'));
    } finally {
      this.busy.set(false);
    }
  }

  async acknowledgeInvalid(recordId: string): Promise<void> {
    const preview = this.preview();
    if (!preview || preview.status !== 'Preview') {
      return;
    }

    this.busy.set(true);
    try {
      this.applyPreview(await firstValueFrom(this.api.updateImportRecord(preview.id, recordId, false, true)));
      this.error.set(null);
    } catch (err) {
      this.error.set(this.readError(err, 'Não foi possível revisar a linha inválida.'));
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
      this.applyPreview(await firstValueFrom(this.api.assignImportRecordCategory(preview.id, recordId, categoryId)));
      this.error.set(null);
    } catch (err) {
      this.error.set(this.readError(err, 'Não foi possível atualizar a categoria.'));
    } finally {
      this.busy.set(false);
    }
  }

  canAdjustInternationalAmount(
    document: ImportedDocumentDto,
    record: ImportPreviewDto['documents'][number]['records'][number],
    status: ImportPreviewDto['status'],
  ): boolean {
    return status === 'Preview'
      && document.documentType === 'CreditCardInvoice'
      && record.status !== 'Invalid'
      && record.status !== 'Skipped'
      && !!record.inconsistency?.startsWith('Compra internacional:');
  }

  async adjustAmount(
    record: ImportPreviewDto['documents'][number]['records'][number],
    raw: string,
  ): Promise<void> {
    const preview = this.preview();
    const amount = Number(raw);
    if (!preview || preview.status !== 'Preview' || !Number.isFinite(amount) || amount <= 0 || amount === record.amount) {
      return;
    }

    this.busy.set(true);
    try {
      this.applyPreview(await firstValueFrom(this.api.updateImportRecord(
        preview.id,
        record.id,
        record.includeOnConfirm,
        false,
        record.omitReason,
        amount,
      )));
      this.error.set(null);
    } catch (err) {
      this.error.set(this.readError(err, 'Não foi possível ajustar o valor em reais.'));
      await this.reloadPreview(preview.id);
    } finally {
      this.busy.set(false);
    }
  }

  categoryRequired(kind: TransactionKind): boolean {
    return needsCategory(kind);
  }

  categoryLabel(categoryId: string | null, kind?: TransactionKind): string {
    return this.categories().find((item) => item.id === categoryId)?.displayName
      ?? (kind && !needsCategory(kind) ? 'Sem categoria' : 'Pendente');
  }

  async confirm(): Promise<void> {
    const preview = this.preview();
    if (!preview || preview.status !== 'Preview' || this.busy()) {
      return;
    }

    const pending = preview.documents.find((document) => document.requiresManualSelection || (!document.accountId && !document.creditCardId));
    if (pending) {
      this.error.set(this.missingDestinationMessage(pending));
      return;
    }

    this.busy.set(true);
    try {
      if (this.replacement()?.requiresReplacement && !this.replacePositions()) {
        this.error.set('Já existe posição vigente para esta conta e data. Revise a comparação e marque a substituição.');
        this.busy.set(false);
        return;
      }

      this.applyPreview(await firstValueFrom(this.api.confirmImport(preview.id, this.replacePositions())));
      this.clearDraft(preview.id);
      this.error.set(null);
    } catch (err) {
      this.error.set(this.readError(err, 'A confirmação foi bloqueada. Resolva destino, mapeamento, OCR, linhas inválidas, duplicidades ou divergência de saldo.'));
      const id = preview.id;
      this.applyPreview(await firstValueFrom(this.api.importPreview(id)));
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
      await firstValueFrom(this.api.cancelImport(preview.id));
      this.clearDraft(preview.id);
      this.error.set(null);
      await this.router.navigate(['/importacoes']);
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
      await firstValueFrom(this.api.reverseImport(preview.id));
      this.clearDraft(preview.id);
      this.error.set(null);
      await this.router.navigate(['/importacoes']);
    } catch (err) {
      this.error.set(this.readError(err, 'Não foi possível reverter a importação.'));
    } finally {
      this.busy.set(false);
    }
  }

  private async loadReplacement(batchId: string): Promise<void> {
    try {
      this.replacement.set(await firstValueFrom(this.api.positionReplacementPreview(batchId)));
    } catch {
      this.replacement.set(null);
    }
  }

  private async reloadPreview(id: string): Promise<void> {
    this.applyPreview(await firstValueFrom(this.api.importPreview(id)));
  }

  private applyPreview(preview: ImportPreviewDto): void {
    void this.loadReplacement(preview.id);
    this.preview.set(preview);
    for (const document of preview.documents) {
      this.prepareTarget(document);
      this.prepareMapping(document);
    }
    this.restoreDraft(preview.id);
  }

  private draftKey(batchId: string): string {
    return `ff-import-draft-${batchId}`;
  }

  private persistDraft(): void {
    const preview = this.preview();
    if (!preview || preview.status !== 'Preview') {
      return;
    }

    const draft: ImportPreviewDraft = { targets: {}, mappings: {} };
    for (const document of preview.documents) {
      const target = this.targetForm(document.id).getRawValue() as ImportPreviewDraft['targets'][string];
      draft.targets[document.id] = target;
      if (document.csvHeaders.length > 0) {
        draft.mappings[document.id] = this.mappingForm(document.id).getRawValue() as ImportPreviewDraft['mappings'][string];
      }
    }

    sessionStorage.setItem(this.draftKey(preview.id), JSON.stringify(draft));
  }

  private restoreDraft(batchId: string): void {
    const preview = this.preview();
    if (!preview || preview.id !== batchId || preview.status !== 'Preview') {
      return;
    }

    const raw = sessionStorage.getItem(this.draftKey(batchId));
    if (!raw) {
      return;
    }

    try {
      const draft = JSON.parse(raw) as ImportPreviewDraft;
      for (const document of preview.documents) {
        const target = draft.targets?.[document.id];
        if (target) {
          this.targetForm(document.id).patchValue(target);
          this.documentTypes.update((current) => ({ ...current, [document.id]: target.documentType }));
        }

        const mapping = draft.mappings?.[document.id];
        if (mapping && document.csvHeaders.length > 0) {
          this.mappingForm(document.id).patchValue(mapping);
        }
      }
      this.formTick.update((value) => value + 1);
    } catch {
      sessionStorage.removeItem(this.draftKey(batchId));
    }
  }

  private clearDraft(batchId: string): void {
    sessionStorage.removeItem(this.draftKey(batchId));
  }

  private clearTargetDraft(documentId: string): void {
    const preview = this.preview();
    if (!preview) {
      return;
    }

    this.persistDraft();
    const raw = sessionStorage.getItem(this.draftKey(preview.id));
    if (!raw) {
      return;
    }

    try {
      const draft = JSON.parse(raw) as ImportPreviewDraft;
      delete draft.targets[documentId];
      sessionStorage.setItem(this.draftKey(preview.id), JSON.stringify(draft));
    } catch {
      sessionStorage.removeItem(this.draftKey(preview.id));
    }
  }

  private clearMappingDraft(documentId: string): void {
    const preview = this.preview();
    if (!preview) {
      return;
    }

    this.persistDraft();
    const raw = sessionStorage.getItem(this.draftKey(preview.id));
    if (!raw) {
      return;
    }

    try {
      const draft = JSON.parse(raw) as ImportPreviewDraft;
      delete draft.mappings[documentId];
      sessionStorage.setItem(this.draftKey(preview.id), JSON.stringify(draft));
    } catch {
      sessionStorage.removeItem(this.draftKey(preview.id));
    }
  }

  private prepareTarget(document: ImportedDocumentDto): void {
    const form = this.targetForm(document.id);
    const currentTarget = document.creditCardId
      ? `card:${document.creditCardId}`
      : document.accountId
        ? `account:${document.accountId}`
        : '';
    const documentType = document.documentType === 'Unknown' ? 'BankStatement' : document.documentType;
    form.patchValue({
      institutionId: document.institutionId ?? '',
      target: currentTarget,
      documentType,
    });
    this.documentTypes.update((current) => ({ ...current, [document.id]: documentType }));
  }

  private selectedDocumentType(documentId: string): FinancialDocumentType {
    return this.documentTypes()[documentId]
      ?? (this.targetForm(documentId).controls['documentType'].value as FinancialDocumentType);
  }

  private isCompatibleAccount(type: FinancialDocumentType, kind: AccountDto['kind']): boolean {
    if (type === 'InvestmentMovements' || type === 'InvestmentPosition') {
      return kind === 'Investment';
    }
    if (type === 'BankStatement') {
      return kind === 'Checking' || kind === 'Savings';
    }
    return false;
  }

  private isCompatibleTarget(type: FinancialDocumentType, target: string): boolean {
    if (!target) {
      return true;
    }
    if (target.startsWith('card:')) {
      return type === 'CreditCardInvoice' && this.cards().some((card) => card.id === target.slice(5));
    }
    if (target.startsWith('account:')) {
      const account = this.accounts().find((item) => item.id === target.slice(8));
      return !!account && this.isCompatibleAccount(type, account.kind);
    }
    return false;
  }

  private prepareMapping(document: ImportedDocumentDto): void {
    if (document.csvHeaders.length === 0) {
      return;
    }

    const form = this.mappingForm(document.id);
    if (form.dirty && !document.requiresCsvMapping) {
      return;
    }

    if (document.csvMapping) {
      form.patchValue({
        dateColumn: document.csvMapping.dateColumn,
        descriptionColumn: document.csvMapping.descriptionColumn,
        amountColumn: document.csvMapping.amountColumn ?? '',
        debitColumn: document.csvMapping.debitColumn ?? '',
        creditColumn: document.csvMapping.creditColumn ?? '',
        externalIdColumn: document.csvMapping.externalIdColumn ?? '',
        balanceColumn: document.csvMapping.balanceColumn ?? '',
      });
      form.markAsPristine();
      return;
    }

    if (form.dirty) {
      return;
    }

    form.patchValue({
      dateColumn: this.findHeader(document.csvHeaders, ['data', 'date', 'dtposted']) ?? document.csvHeaders[0] ?? '',
      descriptionColumn: this.findHeader(document.csvHeaders, ['historico', 'descricao', 'description', 'memo', 'lancamento']) ?? document.csvHeaders[1] ?? '',
      amountColumn: this.findHeader(document.csvHeaders, ['valor', 'amount', 'trnamt']) ?? '',
      debitColumn: this.findHeader(document.csvHeaders, ['debito', 'debit', 'saida']) ?? '',
      creditColumn: this.findHeader(document.csvHeaders, ['credito', 'credit', 'entrada']) ?? '',
      externalIdColumn: this.findHeader(document.csvHeaders, ['fitid', 'documento', 'identificador', 'id']) ?? '',
      balanceColumn: this.findHeader(document.csvHeaders, ['saldo', 'balance']) ?? '',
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
