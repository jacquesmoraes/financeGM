import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { map } from 'rxjs';
import {
  AccountDto,
  AccountKind,
  AccountOwnership,
  CategorizationRuleDto,
  CategoryDto,
  CardOverviewDto,
  CreditCardDto,
  CreditCardInvoiceDto,
  CsvColumnMappingDto,
  BudgetOverviewDto,
  InvestmentOverviewDto,
  PositionReplacementPreviewDto,
  PositionSnapshotHistoryDto,
  NetWorthOverviewDto,
  PatrimonialAssetDto,
  LiabilityDto,
  PatrimonialAssetKind,
  LiabilityKind,
  BackupDto,
  GoalOverviewDto,
  GoalDto,
  GoalKind,
  GoalMetric,
  GoalStatus,
  GoalRecurrence,
  DashboardDto,
  DashboardQuery,
  ExpensesAnalysisDto,
  FinancialReportDto,
  FinancialDocumentType,
  ImportBatchSummaryDto,
  ImportPreviewDto,
  InstitutionDto,
  InvitationDto,
  MonthlyCloseDto,
  MemberDto,
  ReconciliationDto,
  ReconciliationKind,
  RuleMatchType,
  CreateManualExpenseRequest,
  ExpenseLabelDto,
  SimilarTransactionsDto,
  TransactionDto,
  TransactionKind,
  TransactionTraceDto,
} from './models';
import { sortByLabel } from './sort-pt-br';

@Injectable({ providedIn: 'root' })
export class FinanceApiService {
  private readonly http = inject(HttpClient);

  members() {
    return this.http.get<MemberDto[]>('/api/members').pipe(map((items) => sortByLabel(items, (item) => item.displayName)));
  }

  invitations() {
    return this.http.get<InvitationDto[]>('/api/invitations');
  }

  createInvitation(email: string) {
    return this.http.post<InvitationDto>('/api/invitations', { email });
  }

  institutions() {
    return this.http.get<InstitutionDto[]>('/api/institutions').pipe(map((items) => sortByLabel(items, (item) => item.name)));
  }

  saveInstitution(payload: { name: string; code: string | null; isActive: boolean }, id?: string) {
    return id
      ? this.http.put<InstitutionDto>(`/api/institutions/${id}`, payload)
      : this.http.post<InstitutionDto>('/api/institutions', payload);
  }

  accounts(filters?: {
    ownerUserId?: string;
    ownership?: AccountOwnership;
    institutionId?: string;
    kind?: AccountKind;
  }) {
    let params = new HttpParams();
    if (filters?.ownerUserId) params = params.set('ownerUserId', filters.ownerUserId);
    if (filters?.ownership) params = params.set('ownership', filters.ownership);
    if (filters?.institutionId) params = params.set('institutionId', filters.institutionId);
    if (filters?.kind) params = params.set('kind', filters.kind);
    return this.http.get<AccountDto[]>('/api/accounts', { params }).pipe(map((items) => sortByLabel(items, (item) => item.name)));
  }

  saveAccount(
    payload: {
      institutionId: string;
      name: string;
      kind: AccountKind;
      ownership: AccountOwnership;
      ownerUserId: string | null;
      isActive: boolean;
      validFromMonth?: string | null;
      validToMonth?: string | null;
    },
    id?: string,
  ) {
    return id
      ? this.http.put<AccountDto>(`/api/accounts/${id}`, payload)
      : this.http.post<AccountDto>('/api/accounts', payload);
  }

  cardOverviews() {
    return this.http.get<CardOverviewDto[]>('/api/cards');
  }

  cardInvoice(id: string) {
    return this.http.get<CreditCardInvoiceDto>(`/api/cards/invoices/${id}`);
  }

  creditCards(filters?: { holderUserId?: string; institutionId?: string }) {
    let params = new HttpParams();
    if (filters?.holderUserId) params = params.set('holderUserId', filters.holderUserId);
    if (filters?.institutionId) params = params.set('institutionId', filters.institutionId);
    return this.http.get<CreditCardDto[]>('/api/credit-cards', { params }).pipe(map((items) => sortByLabel(items, (item) => item.name)));
  }

  saveCreditCard(
    payload: {
      institutionId: string;
      holderUserId: string;
      name: string;
      lastFourDigits: string | null;
      creditLimit: number | null;
      closingDay: number | null;
      dueDay: number | null;
      isActive: boolean;
      validFromMonth?: string | null;
      validToMonth?: string | null;
    },
    id?: string,
  ) {
    return id
      ? this.http.put<CreditCardDto>(`/api/credit-cards/${id}`, payload)
      : this.http.post<CreditCardDto>('/api/credit-cards', payload);
  }

  imports() {
    return this.http.get<ImportBatchSummaryDto[]>('/api/imports');
  }

  importPreview(id: string) {
    return this.http.get<ImportPreviewDto>(`/api/imports/${id}`);
  }

  uploadImport(files: File[], target?: { accountId?: string; creditCardId?: string; institutionId?: string; documentType?: FinancialDocumentType }) {
    const form = new FormData();
    for (const file of files) {
      form.append('files', file);
    }
    if (target?.accountId) form.append('accountId', target.accountId);
    if (target?.creditCardId) form.append('creditCardId', target.creditCardId);
    if (target?.institutionId) form.append('institutionId', target.institutionId);
    if (target?.documentType) form.append('documentType', target.documentType);
    return this.http.post<ImportPreviewDto>('/api/imports', form);
  }

  selectImportTarget(
    batchId: string,
    documentId: string,
    payload: {
      institutionId: string | null;
      accountId: string | null;
      creditCardId: string | null;
      documentType: FinancialDocumentType;
      confirmInstitutionMismatch?: boolean;
    },
  ) {
    return this.http.post<ImportPreviewDto>(`/api/imports/${batchId}/documents/${documentId}/target`, payload);
  }

  mapImportCsv(batchId: string, documentId: string, mapping: CsvColumnMappingDto) {
    return this.http.post<ImportPreviewDto>(`/api/imports/${batchId}/documents/${documentId}/csv-mapping`, mapping);
  }

  updateImportRecord(
    batchId: string,
    recordId: string,
    includeOnConfirm: boolean,
    acknowledgeInvalid = false,
    omitReason: string | null = null,
    amount: number | null = null,
  ) {
    return this.http.patch<ImportPreviewDto>(`/api/imports/${batchId}/records/${recordId}`, {
      includeOnConfirm,
      acknowledgeInvalid,
      omitReason,
      amount,
    });
  }

  updateImportManualMatch(batchId: string, recordId: string, accept: boolean, manualTransactionId: string | null = null) {
    return this.http.patch<ImportPreviewDto>(`/api/imports/${batchId}/records/${recordId}/manual-match`, { accept, manualTransactionId });
  }

  assignImportRecordCategory(batchId: string, recordId: string, categoryId: string) {
    return this.http.patch<ImportPreviewDto>(`/api/imports/${batchId}/records/${recordId}/category`, { categoryId, createRule: false });
  }

  confirmImport(batchId: string, replacePositions = false) {
    return this.http.post<ImportPreviewDto>(`/api/imports/${batchId}/confirm`, {}, {
      params: replacePositions ? { replacePositions: true } : {},
    });
  }

  positionReplacementPreview(batchId: string) {
    return this.http.get<PositionReplacementPreviewDto>(`/api/imports/${batchId}/position-replacement`);
  }

  cancelImport(batchId: string) {
    return this.http.post<void>(`/api/imports/${batchId}/cancel`, {});
  }

  reverseImport(batchId: string) {
    return this.http.post<void>(`/api/imports/${batchId}/reverse`, {});
  }

  transactions(filters?: {
    from?: string;
    to?: string;
    accountId?: string;
    creditCardId?: string;
    kind?: TransactionKind;
    pendingOnly?: boolean;
    categoryId?: string;
    institutionId?: string;
    holderUserId?: string;
    search?: string;
    competenceMonth?: string;
    cashFlow?: string;
    competenceFrom?: string;
    competenceTo?: string;
  }) {
    let params = new HttpParams();
    if (filters?.from) params = params.set('from', filters.from);
    if (filters?.to) params = params.set('to', filters.to);
    if (filters?.accountId) params = params.set('accountId', filters.accountId);
    if (filters?.creditCardId) params = params.set('creditCardId', filters.creditCardId);
    if (filters?.kind) params = params.set('kind', filters.kind);
    if (filters?.pendingOnly) params = params.set('pendingOnly', 'true');
    if (filters?.categoryId) params = params.set('categoryId', filters.categoryId);
    if (filters?.institutionId) params = params.set('institutionId', filters.institutionId);
    if (filters?.holderUserId) params = params.set('holderUserId', filters.holderUserId);
    if (filters?.search) params = params.set('search', filters.search);
    if (filters?.competenceMonth) params = params.set('competenceMonth', filters.competenceMonth);
    if (filters?.cashFlow) params = params.set('cashFlow', filters.cashFlow);
    if (filters?.competenceFrom) params = params.set('competenceFrom', filters.competenceFrom);
    if (filters?.competenceTo) params = params.set('competenceTo', filters.competenceTo);
    return this.http.get<TransactionDto[]>('/api/transactions', { params });
  }

  monthlyReport(year: number, month: number, view: string) {
    return this.http.get<FinancialReportDto>('/api/reports/monthly', {
      params: new HttpParams().set('year', String(year)).set('month', String(month)).set('view', view),
    });
  }

  annualReport(year: number, view: string) {
    return this.http.get<FinancialReportDto>('/api/reports/annual', {
      params: new HttpParams().set('year', String(year)).set('view', view),
    });
  }

  monthlyReportPdf(year: number, month: number, view: string) {
    return this.http.get('/api/reports/monthly/pdf', {
      params: new HttpParams().set('year', String(year)).set('month', String(month)).set('view', view),
      responseType: 'blob',
    });
  }

  annualReportPdf(year: number, view: string) {
    return this.http.get('/api/reports/annual/pdf', {
      params: new HttpParams().set('year', String(year)).set('view', view),
      responseType: 'blob',
    });
  }

  exportMovements(format: 'csv' | 'json', year: number, month: number | undefined, view: string) {
    let params = new HttpParams().set('format', format).set('year', String(year)).set('view', view);
    if (month) params = params.set('month', String(month));
    return this.http.get('/api/reports/export', { params, responseType: 'blob' });
  }

  dashboard(filters?: DashboardQuery) {
    return this.http.get<DashboardDto>('/api/dashboard', { params: this.dashboardParams(filters) });
  }

  expenses(competenceMonth: string, filters?: DashboardQuery) {
    let params = this.dashboardParams(filters);
    params = params.set('competenceMonth', competenceMonth);
    return this.http.get<ExpensesAnalysisDto>('/api/expenses', { params });
  }

  private dashboardParams(filters?: DashboardQuery): HttpParams {
    let params = new HttpParams();
    if (filters?.year) params = params.set('year', String(filters.year));
    if (filters?.month) params = params.set('month', String(filters.month));
    if (filters?.from) params = params.set('from', filters.from);
    if (filters?.to) params = params.set('to', filters.to);
    if (filters?.holderUserId) params = params.set('holderUserId', filters.holderUserId);
    if (filters?.institutionId) params = params.set('institutionId', filters.institutionId);
    if (filters?.accountId) params = params.set('accountId', filters.accountId);
    if (filters?.creditCardId) params = params.set('creditCardId', filters.creditCardId);
    if (filters?.categoryId) params = params.set('categoryId', filters.categoryId);
    if (filters?.view) params = params.set('view', filters.view);
    return params;
  }

  createManualExpense(payload: CreateManualExpenseRequest) {
    return this.http.post<TransactionDto>('/api/transactions', payload);
  }

  deleteManualExpense(id: string) {
    return this.http.delete(`/api/transactions/${id}`);
  }

  similarTransactions(id: string) {
    return this.http.get<SimilarTransactionsDto>(`/api/transactions/${id}/similar`);
  }

  assignTransactionCategory(id: string, categoryId: string, createRule: boolean, applyToSimilar = false) {
    return this.http.post<TransactionDto>(`/api/transactions/${id}/category`, { categoryId, createRule, applyToSimilar });
  }

  assignTransactionKind(id: string, kind: TransactionKind) {
    return this.http.post<TransactionDto>(`/api/transactions/${id}/kind`, { kind });
  }

  transactionTrace(id: string) {
    return this.http.get<TransactionTraceDto>(`/api/transactions/${id}/trace`);
  }

  expenseLabels() {
    return this.http.get<ExpenseLabelDto[]>('/api/expense-labels').pipe(map((items) => sortByLabel(items, (item) => item.name)));
  }

  saveExpenseLabel(payload: { name: string; description: string }, id?: string) {
    return id ? this.http.put<ExpenseLabelDto>(`/api/expense-labels/${id}`, payload) : this.http.post<ExpenseLabelDto>('/api/expense-labels', payload);
  }

  deleteExpenseLabel(id: string) {
    return this.http.delete(`/api/expense-labels/${id}`);
  }

  similarLabelCount(id: string) {
    return this.http.get<number>(`/api/transactions/${id}/similar-labels`);
  }

  assignTransactionLabels(id: string, labelIds: string[], applyToSimilar = false) {
    return this.http.post<TransactionDto>(`/api/transactions/${id}/labels`, { labelIds, applyToSimilar });
  }

  categories() {
    return this.http.get<CategoryDto[]>('/api/categories').pipe(map((items) => sortByLabel(items, (item) => item.displayName)));
  }

  saveCategory(payload: { name: string; parentId: string | null; isActive: boolean }, id?: string) {
    return id ? this.http.put<CategoryDto>(`/api/categories/${id}`, payload) : this.http.post<CategoryDto>('/api/categories', payload);
  }

  deleteCategory(id: string) {
    return this.http.delete(`/api/categories/${id}`);
  }

  categorizationRules() {
    return this.http.get<CategorizationRuleDto[]>('/api/categorization-rules');
  }

  saveCategorizationRule(
    payload: {
      categoryId: string;
      pattern: string;
      matchType: RuleMatchType;
      priority: number;
      isActive: boolean;
      institutionId?: string | null;
      accountId?: string | null;
      creditCardId?: string | null;
      kindOverride?: TransactionKind | null;
    },
    id?: string,
  ) {
    return id
      ? this.http.put<CategorizationRuleDto>(`/api/categorization-rules/${id}`, payload)
      : this.http.post<CategorizationRuleDto>('/api/categorization-rules', payload);
  }

  applyCategorizationRule(id: string) {
    return this.http.post(`/api/categorization-rules/${id}/apply`, {});
  }

  reconciliations() {
    return this.http.get<ReconciliationDto[]>('/api/reconciliations');
  }

  suggestReconciliations() {
    return this.http.post<ReconciliationDto[]>('/api/reconciliations/suggest', {});
  }

  confirmReconciliation(id: string) {
    return this.http.post<ReconciliationDto>(`/api/reconciliations/${id}/confirm`, {});
  }

  rejectReconciliation(id: string) {
    return this.http.post<ReconciliationDto>(`/api/reconciliations/${id}/reject`, {});
  }

  undoReconciliation(id: string) {
    return this.http.post<ReconciliationDto>(`/api/reconciliations/${id}/undo`, {});
  }

  linkReconciliation(leftTransactionId: string, rightTransactionId: string, kind: ReconciliationKind, amount?: number) {
    return this.http.post('/api/reconciliations/manual', { leftTransactionId, rightTransactionId, kind, amount });
  }

  monthlyClose(competenceMonth: string) {
    return this.http.get<MonthlyCloseDto>('/api/monthly-close', {
      params: new HttpParams().set('competenceMonth', competenceMonth),
    });
  }

  closeMonth(competenceMonth: string) {
    return this.http.post<MonthlyCloseDto>(`/api/monthly-close/${competenceMonth}/close`, {});
  }

  reopenMonth(competenceMonth: string) {
    return this.http.post<MonthlyCloseDto>(`/api/monthly-close/${competenceMonth}/reopen`, {});
  }

  confirmCoverage(
    competenceMonth: string,
    request: {
      accountId: string | null;
      creditCardId: string | null;
      documentType: string;
      kind: string;
      reason: string;
      importedDocumentId?: string | null;
    },
  ) {
    return this.http.post<MonthlyCloseDto>(`/api/monthly-close/${competenceMonth}/confirm-coverage`, request);
  }

  revertCoverage(
    competenceMonth: string,
    request: {
      accountId: string | null;
      creditCardId: string | null;
      documentType: string;
    },
  ) {
    return this.http.post<MonthlyCloseDto>(`/api/monthly-close/${competenceMonth}/revert-coverage`, request);
  }

  budget(competenceMonth: string) {
    return this.http.get<BudgetOverviewDto>('/api/budget', {
      params: new HttpParams().set('competenceMonth', competenceMonth),
    });
  }

  investments(asOf?: string) {
    let params = new HttpParams();
    if (asOf) {
      params = params.set('asOf', asOf);
    }

    return this.http.get<InvestmentOverviewDto>('/api/investments', { params });
  }

  investmentPositionHistory() {
    return this.http.get<PositionSnapshotHistoryDto[]>('/api/investments/positions/history');
  }

  validatePositionCompleteness(snapshotId: string, payload: { reason: string; evidence: string; documentId?: string | null }) {
    return this.http.post(`/api/investments/positions/${snapshotId}/validate-completeness`, payload);
  }

  netWorth(asOf?: string) {
    let params = new HttpParams();
    if (asOf) {
      params = params.set('asOf', asOf);
    }

    return this.http.get<NetWorthOverviewDto>('/api/net-worth', { params }).pipe(
      map((overview) => ({
        ...overview,
        assets: sortByLabel(overview.assets, (item) => item.name),
        liabilities: sortByLabel(overview.liabilities, (item) => item.name),
      })),
    );
  }

  goals(year?: number, month?: number) {
    let params = new HttpParams();
    if (year) {
      params = params.set('year', year);
    }
    if (month) {
      params = params.set('month', month);
    }

    return this.http.get<GoalOverviewDto>('/api/goals', { params });
  }

  saveGoal(payload: {
    name: string;
    kind: GoalKind;
    metric: GoalMetric;
    status: GoalStatus;
    recurrence: GoalRecurrence;
    year: number;
    targetAmount: number | null;
    targetDate: string | null;
    linkedAssetId: string | null;
    linkedLiabilityId: string | null;
    targetConfirmed: boolean;
    notes: string | null;
    isActive: boolean;
  }, id?: string) {
    return id ? this.http.put<GoalDto>(`/api/goals/${id}`, payload) : this.http.post<GoalDto>('/api/goals', payload);
  }

  addGoalProgress(id: string, payload: { referenceDate: string; amount: number | null; completed: boolean; note: string | null }) {
    return this.http.post<GoalDto>(`/api/goals/${id}/progress`, payload);
  }

  saveAsset(payload: {
    name: string;
    kind: PatrimonialAssetKind;
    ownerUserId: string | null;
    isActive: boolean;
    amount: number | null;
    referenceDate: string | null;
    note: string | null;
  }, id?: string) {
    return id
      ? this.http.put<PatrimonialAssetDto>(`/api/net-worth/assets/${id}`, payload)
      : this.http.post<PatrimonialAssetDto>('/api/net-worth/assets', payload);
  }

  addAssetValuation(id: string, payload: { referenceDate: string; amount: number; note: string | null }) {
    return this.http.post<PatrimonialAssetDto>(`/api/net-worth/assets/${id}/valuations`, payload);
  }

  saveLiability(payload: {
    name: string;
    kind: LiabilityKind;
    ownerUserId: string | null;
    isActive: boolean;
    amount: number | null;
    referenceDate: string | null;
    note: string | null;
  }, id?: string) {
    return id
      ? this.http.put<LiabilityDto>(`/api/net-worth/liabilities/${id}`, payload)
      : this.http.post<LiabilityDto>('/api/net-worth/liabilities', payload);
  }

  addLiabilityValuation(id: string, payload: { referenceDate: string; amount: number; note: string | null }) {
    return this.http.post<LiabilityDto>(`/api/net-worth/liabilities/${id}/valuations`, payload);
  }

  backups() {
    return this.http.get<BackupDto[]>('/api/backups');
  }

  createBackup() {
    return this.http.post<BackupDto>('/api/backups', {});
  }

  downloadBackup(fileName: string) {
    return this.http.get(`/api/backups/${encodeURIComponent(fileName)}`, { responseType: 'blob' });
  }

  deleteBackup(fileName: string) {
    return this.http.delete(`/api/backups/${encodeURIComponent(fileName)}`);
  }

  restoreBackup(file: File, confirm: boolean) {
    const body = new FormData();
    body.append('file', file);
    body.append('confirm', String(confirm));
    return this.http.post('/api/backups/restore', body);
  }

  saveBudget(payload: {
    competenceMonth: string;
    familyExpenseLimit: number | null;
    monthlyContributionTarget: number | null;
    annualContributionTarget: number | null;
    categoryLimits: { categoryId: string; limitAmount: number | null }[];
  }) {
    return this.http.put<BudgetOverviewDto>('/api/budget', payload);
  }
}
