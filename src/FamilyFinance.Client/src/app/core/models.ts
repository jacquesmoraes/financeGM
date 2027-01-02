export type WorkspaceType = 'Personal' | 'Business';
export type WorkspaceRole = 'Owner' | 'Member';
export type AccountKind = 'Checking' | 'Savings' | 'Investment';
export type PatrimonialAssetKind = 'RealEstate' | 'Land' | 'Vehicle' | 'Other';
export type LiabilityKind = 'Financing' | 'Loan' | 'Other';
export type GoalKind = 'Financial' | 'Qualitative' | 'Recurring';
export type GoalMetric =
  | 'Manual'
  | 'MonthlyExpenses'
  | 'MonthlyContributions'
  | 'AnnualContributions'
  | 'LiabilityPayoff'
  | 'NetWorth'
  | 'EmergencyReserve';
export type GoalStatus = 'Open' | 'InProgress' | 'Completed' | 'Cancelled';
export type GoalTrackingState = 'InsufficientData' | 'WithinTargetSoFar' | 'Achieved' | 'Exceeded' | 'Manual' | 'BelowTarget';
export type GoalRecurrence = 'None' | 'Monthly';
export type AccountOwnership = 'Individual' | 'Joint';
export type InvitationStatus = 'Pending' | 'Accepted' | 'Revoked' | 'Expired';

export interface UserDto {
  id: string;
  email: string;
  displayName: string;
}

export interface WorkspaceDto {
  id: string;
  name: string;
  type: WorkspaceType;
  role: WorkspaceRole;
}

export interface AuthResponse {
  accessToken: string;
  expiresAt: string;
  user: UserDto;
  workspaces: WorkspaceDto[];
}

export interface SetupStatusResponse {
  requiresBootstrap: boolean;
}

export interface MemberDto {
  userId: string;
  email: string;
  displayName: string;
  role: WorkspaceRole;
  joinedAt: string;
}

export interface InvitationDto {
  id: string;
  email: string;
  status: InvitationStatus;
  expiresAt: string;
  createdAt: string;
  inviteToken: string | null;
}

export interface InstitutionDto {
  id: string;
  name: string;
  code: string | null;
  isActive: boolean;
}

export interface AccountDto {
  id: string;
  institutionId: string;
  institutionName: string;
  name: string;
  kind: AccountKind;
  ownership: AccountOwnership;
  ownerUserId: string | null;
  ownerDisplayName: string | null;
  currency: string;
  isActive: boolean;
  validFromMonth: string | null;
  validToMonth: string | null;
}

export interface CreditCardDto {
  id: string;
  institutionId: string;
  institutionName: string;
  holderUserId: string;
  holderDisplayName: string;
  name: string;
  lastFourDigits: string | null;
  creditLimit: number | null;
  closingDay: number | null;
  dueDay: number | null;
  isActive: boolean;
  validFromMonth: string | null;
  validToMonth: string | null;
}

export type DocumentFormat = 'Pdf' | 'Ofx' | 'Csv' | 'Xlsx';
export type FinancialDocumentType = 'Unknown' | 'BankStatement' | 'CreditCardInvoice' | 'InvestmentMovements' | 'InvestmentPosition';
export type ImportBatchStatus = 'Preview' | 'Confirmed' | 'Cancelled' | 'Reversed';
export type ImportRecordStatus = 'Ready' | 'DuplicateSuspect' | 'Invalid' | 'NeedsMapping' | 'Confirmed' | 'Skipped';
export type ManualMatchDecision = 'None' | 'Accepted' | 'Rejected';
export type TransactionKind = 'Income' | 'Expense' | 'Transfer' | 'InvoicePayment' | 'Investment' | 'Refund' | 'Fee' | 'Other';
export type CashDirection = 'Inflow' | 'Outflow';
export type ReviewStatus = 'Pending' | 'Confirmed';
export type BalanceValidationStatus = 'NotProvided' | 'DeclaredOnly' | 'Matched' | 'Divergent';
export type RuleMatchType = 'Exact' | 'Contains' | 'StartsWith' | 'Regex';
export type CategorizationSource = 'None' | 'UserRule' | 'Merchant' | 'ExactDescription' | 'Keyword' | 'FuzzyMerchant' | 'ExternalProvider' | 'Manual';
export type ReconciliationKind = 'InvoicePayment' | 'InternalTransfer';
export type ReconciliationStatus = 'Suggested' | 'Confirmed' | 'Rejected' | 'Undone' | 'Invalidated';
export type InvoiceStatus = 'Open' | 'Closed' | 'Paid' | 'PartiallyPaid' | 'Overdue';
export type InstallmentStatus = 'Projected' | 'Posted' | 'Cancelled';
export type MonthlyCloseStatus = 'Open' | 'Closed';
export type InvestmentMovementKind =
  | 'Contribution'
  | 'ExternalRedemption'
  | 'Application'
  | 'InternalRedemption'
  | 'Yield'
  | 'Dividend'
  | 'Maturity'
  | 'Transfer'
  | 'Other';

export interface CategoryDto {
  id: string;
  parentId: string | null;
  name: string;
  displayName: string;
  isActive: boolean;
  canDelete: boolean;
}

export interface CategorizationRuleDto {
  id: string;
  categoryId: string;
  categoryName: string;
  pattern: string;
  matchType: RuleMatchType;
  priority: number;
  isActive: boolean;
  institutionId: string | null;
  accountId: string | null;
  creditCardId: string | null;
  kindOverride: TransactionKind | null;
}

export interface ReconciliationDto {
  id: string;
  kind: ReconciliationKind;
  status: ReconciliationStatus;
  confidence: number;
  leftTransactionId: string;
  leftDescription: string;
  leftDate: string;
  leftAmount: number;
  rightTransactionId: string;
  rightDescription: string;
  rightDate: string;
  rightAmount: number;
  amount: number;
  leftAccountName: string | null;
  leftCardName: string | null;
  leftInstitutionName: string | null;
  rightAccountName: string | null;
  rightCardName: string | null;
  rightInstitutionName: string | null;
  leftLabels?: ExpenseLabelDto[];
  rightLabels?: ExpenseLabelDto[];
}

export interface TransactionTraceDto {
  transactionId: string;
  importBatchId: string | null;
  importedDocumentId: string | null;
  importRecordId: string | null;
  originalFileName: string | null;
  parserId: string | null;
  categoryId: string | null;
  categoryName: string | null;
  categorizationSource: CategorizationSource;
  categoryConfidence: number | null;
}

export interface ImportBatchSummaryDto {
  id: string;
  status: ImportBatchStatus;
  createdAt: string;
  confirmedAt: string | null;
  reversedAt: string | null;
  documentCount: number;
  recordCount: number;
  duplicateCount: number;
  inconsistencyCount: number;
  fileNames: string[];
}

export interface ImportPreviewSummaryDto {
  found: number;
  newRecords: number;
  duplicates: number;
  categorized: number;
  pendingReview: number;
  incomeTotal: number;
  expenseTotal: number;
  transferTotal: number;
  inconsistencies: number;
  pendingDestinations: number;
  pendingTotal: number;
  invoicePaymentTotal: number;
}

export interface CsvColumnMappingDto {
  dateColumn: string;
  descriptionColumn: string;
  amountColumn: string | null;
  debitColumn: string | null;
  creditColumn: string | null;
  externalIdColumn: string | null;
  balanceColumn?: string | null;
}

export interface ImportRecordDto {
  id: string;
  accountId: string | null;
  creditCardId: string | null;
  externalId: string | null;
  transactionDate: string | null;
  competenceMonth: string;
  originalDescription: string;
  amount: number | null;
  currency: string;
  kind: TransactionKind;
  direction: CashDirection;
  status: ImportRecordStatus;
  inconsistency: string | null;
  includeOnConfirm: boolean;
  omitReason: string | null;
  duplicateReviewDecision: string;
  categoryId: string | null;
  categoryConfidence: number | null;
  categorizationSource: CategorizationSource;
  needsCategoryReview: boolean;
  matchedManualTransactionId: string | null;
  manualMatchDecision: ManualMatchDecision;
  manualMatchCandidates: ManualMatchCandidateDto[];
  labels?: ExpenseLabelDto[];
}

export interface ManualMatchCandidateDto {
  id: string;
  transactionDate: string;
  amount: number;
  userNote: string;
  categoryName: string | null;
  labels?: ExpenseLabelDto[];
}

export interface ImportedDocumentDto {
  id: string;
  originalFileName: string;
  format: DocumentFormat;
  documentType: FinancialDocumentType;
  parserId: string | null;
  layoutVersion: string | null;
  detectionConfidence: number;
  requiresManualSelection: boolean;
  requiresOcr: boolean;
  requiresCsvMapping: boolean;
  csvHeaders: string[];
  csvMapping: CsvColumnMappingDto | null;
  institutionId: string | null;
  accountId: string | null;
  creditCardId: string | null;
  extractedTextPreview: string | null;
  notes: string | null;
  sha256: string;
  openingBalance: number | null;
  closingBalance: number | null;
  closingBalanceDate: string | null;
  coverageStartDate: string | null;
  coverageEndDate: string | null;
  availableBalance: number | null;
  movementNet: number | null;
  expectedClosingBalance: number | null;
  balanceDivergence: number | null;
  balanceValidationStatus: BalanceValidationStatus;
  records: ImportRecordDto[];
}

export interface ImportPreviewDto {
  id: string;
  status: ImportBatchStatus;
  createdAt: string;
  confirmedAt: string | null;
  reversedAt: string | null;
  summary: ImportPreviewSummaryDto;
  documents: ImportedDocumentDto[];
}

export interface TransactionDto {
  id: string;
  accountId: string | null;
  accountName: string | null;
  creditCardId: string | null;
  creditCardName: string | null;
  transactionDate: string;
  competenceMonth: string;
  originalDescription: string;
  amount: number;
  currency: string;
  kind: TransactionKind;
  direction: CashDirection;
  reviewStatus: ReviewStatus;
  importBatchId: string | null;
  categoryId: string | null;
  categoryName: string | null;
  categorizationSource: CategorizationSource;
  categoryConfidence: number | null;
  importedDocumentId: string | null;
  originalFileName: string | null;
  originalKind: TransactionKind;
  isManual: boolean;
  userNote: string | null;
  awaitingStatement: boolean;
  labels?: ExpenseLabelDto[];
}

export interface ExpenseLabelDto {
  id: string;
  name: string;
  description: string;
  canDelete?: boolean;
}

export interface SimilarTransactionsDto {
  openCount: number;
  closedCount: number;
}

export interface CreateManualExpenseRequest {
  transactionDate: string;
  amount: number;
  accountId: string | null;
  creditCardId: string | null;
  description: string;
  categoryId: string | null;
}

export interface PeriodComparisonDto {
  from: string;
  to: string;
  income: number;
  expenses: number;
  result: number;
  incomeChangePercent: number | null;
  expenseChangePercent: number | null;
  previousHasCoverage: boolean;
  isComparable: boolean;
  note: string | null;
}

export interface MonthlyPointDto {
  year: number;
  month: number;
  income: number;
  expenses: number;
}

export interface CheckingAccountBalanceDto {
  accountId: string;
  accountName: string;
  closingBalance: number | null;
  closingBalanceDate: string | null;
  coverageEndDate: string | null;
  periodInflow: number;
  periodOutflow: number;
  periodMovement: number;
}

export interface CheckingBalanceHistoryPointDto {
  year: number;
  month: number;
  result: number;
  closingBalance: number | null;
}

export interface CategorySliceDto {
  categoryId: string | null;
  name: string;
  amount: number;
  sharePercent: number;
}

export interface DashboardDto {
  from: string;
  to: string;
  income: number;
  expenses: number;
  result: number;
  contributions: number;
  grossContributions: number;
  externalRedemptions: number;
  contributionsPartial: boolean;
  contributionPendingCount: number;
  cardExpenses: number;
  invoiceTotal: number;
  futureCommitment: number;
  availableBalance: number | null;
  accountsWithBalance: number;
  pendingReviewCount: number;
  transactionCount: number;
  hasTransactions: boolean;
  previous: PeriodComparisonDto;
  monthly: MonthlyPointDto[];
  expensesByCategory: CategorySliceDto[];
  indicatorNotes: string[];
  view: string;
  dateBasis: string;
  cashInflow: number;
  cashOutflow: number;
  cashMovement: number;
  declaredClosingBalance: number | null;
  bankAvailableBalance: number | null;
  balanceReferenceDate: string | null;
  balanceKind: string;
  accountsWithAvailableBalance: number;
  indicatorsPartial: boolean;
  unknownNatureCount: number;
  missingDocumentCount: number;
  invoiceTotalApplies: boolean;
  futureCommitmentIsCurrent: boolean;
  periodLabel: string;
  checkingAccounts: CheckingAccountBalanceDto[];
  checkingBalanceHistory: CheckingBalanceHistoryPointDto[];
}

export interface ExpensesAnalysisDto {
  competenceMonth: string;
  total: number;
  previousTotal: number;
  changePercent: number | null;
  hasTransactions: boolean;
  byCategory: CategorySliceDto[];
  items: TransactionDto[];
  previousHasCoverage: boolean;
  isPartial: boolean;
  notes: string[];
}

export interface CreditCardInvoiceSummaryDto {
  id: string;
  creditCardId: string;
  competenceMonth: string;
  closingDate: string | null;
  dueDate: string | null;
  totalAmount: number;
  paidAmount: number;
  status: InvoiceStatus;
  declaredTotal: number | null;
  openAmount: number;
}

export interface InvoicePaymentViewDto {
  id: string;
  transactionDate: string;
  originalDescription: string;
  originalAmount: number;
  allocatedToInvoice: number;
  unallocatedRemainder: number;
  labels?: ExpenseLabelDto[];
}

export interface CreditCardInvoiceDto extends CreditCardInvoiceSummaryDto {
  creditCardName: string;
  purchases: TransactionDto[];
  refunds: TransactionDto[];
  payments: InvoicePaymentViewDto[];
  calculatedTotal: number;
  previousBalance: number | null;
  sourceDocumentId: string | null;
  unallocatedPayments: InvoicePaymentViewDto[];
}

export interface InstallmentProjectionDto {
  planId: string;
  creditCardId: string;
  creditCardName: string;
  description: string;
  number: number;
  totalInstallments: number;
  competenceMonth: string;
  amount: number;
  status: InstallmentStatus;
  needsReview: boolean;
}

export interface CardOverviewDto {
  card: CreditCardDto;
  currentInvoice: CreditCardInvoiceSummaryDto | null;
  previousInvoices: CreditCardInvoiceSummaryDto[];
  futureInstallments: InstallmentProjectionDto[];
  futureCommitment: number;
  availableLimit: number | null;
  currentInvoiceMissing: boolean;
  availableLimitIsEstimate: boolean;
  contractedLimit: number | null;
  declaredAvailableLimit: number | null;
  estimatedUsedLimit: number | null;
  referenceDate: string;
}

export interface DashboardQuery {
  year?: number;
  month?: number;
  from?: string;
  to?: string;
  holderUserId?: string;
  institutionId?: string;
  accountId?: string;
  creditCardId?: string;
  categoryId?: string;
  view?: string;
}

export interface ExpectedDocumentDto {
  institutionId: string;
  institutionName: string;
  accountId: string | null;
  creditCardId: string | null;
  targetName: string;
  documentType: FinancialDocumentType;
  imported: boolean;
  importedDocumentId: string | null;
  importBatchId: string | null;
  coverageNote: string | null;
  hasCoverageConfirmation: boolean;
}

export type CoverageConfirmationKind = 'PeriodConfirmed' | 'NoMovement' | 'InvoiceTotalException';

export interface UnreconciledItemDto {
  transactionId: string;
  transactionDate: string;
  description: string;
  amount: number;
  kind: TransactionKind;
  originName: string | null;
  labels?: ExpenseLabelDto[];
}

export interface DataQualityDto {
  categorizedPercent: number;
  documentCoveragePercent: number;
  pendingReviewCount: number;
  pendingDuplicateCount: number;
  divergenceCount: number;
  uninterpretedDocumentCount: number;
  unreconciledCount: number;
  transactionCount: number;
  categorizedCount: number;
}

export interface MonthlyCloseDto {
  competenceMonth: string;
  status: MonthlyCloseStatus;
  canClose: boolean;
  blockReason: string | null;
  closedAt: string | null;
  closedByUserId: string | null;
  closedByDisplayName: string | null;
  expectedDocuments: ExpectedDocumentDto[];
  pendingInstitutions: string[];
  quality: DataQualityDto;
  notes: string[];
  unreconciledItems: UnreconciledItemDto[];
}

export interface UnavailableSectionDto {
  available: boolean;
  note: string;
}

export interface BudgetCategoryLimitInput {
  categoryId: string;
  limitAmount: number | null;
}

export interface UpsertBudgetRequest {
  competenceMonth: string;
  familyExpenseLimit: number | null;
  monthlyContributionTarget: number | null;
  annualContributionTarget: number | null;
  categoryLimits: BudgetCategoryLimitInput[];
}

export interface BudgetCategoryStatusDto {
  categoryId: string;
  parentId: string | null;
  name: string;
  displayName: string;
  planned: number | null;
  realized: number;
  remaining: number | null;
  consumedPercent: number | null;
  overBudget: boolean;
}

export interface BudgetMonthPointDto {
  competenceMonth: string;
  plannedExpenses: number | null;
  realizedExpenses: number;
  realizedContributions: number;
}

export interface BudgetOverviewDto {
  competenceMonth: string;
  year: number;
  hasBudget: boolean;
  hasTransactions: boolean;
  indicatorsPartial: boolean;
  familyExpenseLimit: number | null;
  realizedExpenses: number;
  remainingExpenses: number | null;
  expenseConsumedPercent: number | null;
  expensesOverBudget: boolean;
  projectedExpenses: number | null;
  projectionNote: string | null;
  monthlyContributionTarget: number | null;
  realizedContributions: number;
  remainingContributions: number | null;
  contributionConsumedPercent: number | null;
  annualContributionTarget: number | null;
  realizedAnnualContributions: number;
  remainingAnnualContributions: number | null;
  annualContributionConsumedPercent: number | null;
  categories: BudgetCategoryStatusDto[];
  overBudgetCategories: BudgetCategoryStatusDto[];
  evolution: BudgetMonthPointDto[];
  notes: string[];
  monthClosed: boolean;
  yearClosed: boolean;
}

export interface BudgetReportSectionDto {
  available: boolean;
  note: string;
  plannedExpenses: number | null;
  realizedExpenses: number;
  remainingExpenses: number | null;
  expenseConsumedPercent: number | null;
  plannedContributions: number | null;
  realizedContributions: number;
  annualContributionTarget: number | null;
  realizedAnnualContributions: number;
}

export interface InvestmentHoldingDto {
  assetId: string;
  accountId: string;
  accountName: string;
  institutionId: string;
  institutionName: string;
  holderUserId: string | null;
  name: string;
  assetClass: string;
  referenceDate: string;
  quantity: number | null;
  appliedAmount: number | null;
  marketValue: number;
  netAmount: number | null;
  allocationPercent: number | null;
  importedDocumentId: string | null;
  originalFileName: string | null;
}

export interface InvestmentSliceDto {
  name: string;
  amount: number;
  sharePercent: number;
}

export interface InvestmentEvolutionPointDto {
  referenceDate: string;
  marketValue: number;
  appliedAmount: number | null;
  contributedCapital: number;
}

export interface InvestmentMovementDto {
  id: string;
  transactionDate: string;
  description: string;
  amount: number;
  direction: CashDirection;
  kind: InvestmentMovementKind;
  accountName: string;
  transactionId: string | null;
  importedDocumentId: string | null;
  originalFileName: string | null;
}

export interface InvestmentOverviewDto {
  asOf: string | null;
  hasPositions: boolean;
  indicatorsPartial: boolean;
  hasIncompletePositions: boolean;
  marketValue: number;
  appliedAmount: number | null;
  availableCash: number;
  financialWealth: number;
  grossContributions: number;
  externalRedemptions: number;
  netContributions: number;
  yields: number;
  dividends: number;
  periodGain: number | null;
  periodReturnPercent: number | null;
  returnNote: string | null;
  holdings: InvestmentHoldingDto[];
  byClass: InvestmentSliceDto[];
  byInstitution: InvestmentSliceDto[];
  evolution: InvestmentEvolutionPointDto[];
  movements: InvestmentMovementDto[];
  notes: string[];
}

export interface InvestmentReportSectionDto {
  available: boolean;
  note: string;
  marketValue: number | null;
  appliedAmount: number | null;
  financialWealth: number | null;
  netContributions: number;
  accumulatedNetContributions: number;
  periodGain: number | null;
  periodReturnPercent: number | null;
}

export interface PositionReplacementHoldingDto {
  name: string;
  marketValue: number;
  quantity: number | null;
  appliedAmount: number | null;
}

export interface PositionReplacementItemDto {
  accountId: string;
  accountName: string;
  referenceDate: string;
  requiresReplacement: boolean;
  currentMarketValue: number;
  incomingMarketValue: number;
  currentHoldings: PositionReplacementHoldingDto[];
  incomingHoldings: PositionReplacementHoldingDto[];
}

export interface PositionReplacementPreviewDto {
  requiresReplacement: boolean;
  items: PositionReplacementItemDto[];
}

export interface PositionSnapshotHistoryDto {
  id: string;
  accountId: string;
  accountName: string;
  referenceDate: string;
  isCurrent: boolean;
  isReversed: boolean;
  completeness: string;
  createdAt: string;
  marketValue: number;
}

export interface ReportTraceLineDto {
  transactionId: string;
  transactionDate: string;
  competenceMonth: string;
  originalDescription: string;
  amount: number;
  direction: CashDirection;
  currency: string;
  kind: TransactionKind;
  categoryId: string | null;
  categoryName: string | null;
  accountId: string | null;
  accountName: string | null;
  creditCardId: string | null;
  creditCardName: string | null;
  importedDocumentId: string | null;
  originalFileName: string | null;
  importRecordId: string | null;
  importBatchId: string | null;
  labels?: ExpenseLabelDto[];
}

export interface AnnualMonthStatusDto {
  competenceMonth: string;
  status: string;
  income: number;
  expenses: number;
  documentCoveragePercent: number;
  pendingReviewCount: number;
}

export interface FinancialReportDto {
  kind: string;
  periodLabel: string;
  from: string;
  to: string;
  view: string;
  dateBasis: string;
  hasTransactions: boolean;
  indicatorsPartial: boolean;
  notes: string[];
  income: number;
  expenses: number;
  result: number;
  cashInflow: number;
  cashOutflow: number;
  cashMovement: number;
  contributions: number;
  grossContributions: number;
  externalRedemptions: number;
  cardExpenses: number;
  invoiceTotal: number;
  futureCommitment: number;
  previous: PeriodComparisonDto;
  monthly: MonthlyPointDto[];
  expensesByCategory: CategorySliceDto[];
  quality: DataQualityDto | null;
  closeStatus: string | null;
  months: AnnualMonthStatusDto[];
  lines: ReportTraceLineDto[];
  budget: BudgetReportSectionDto;
  investments: InvestmentReportSectionDto;
  netWorth: NetWorthReportSectionDto;
  goals: GoalsReportSectionDto;
}

export interface ValuationDto {
  id: string;
  referenceDate: string;
  amount: number;
  note: string | null;
}

export interface PatrimonialAssetDto {
  id: string;
  name: string;
  kind: PatrimonialAssetKind;
  ownerUserId: string | null;
  ownerName: string | null;
  isActive: boolean;
  currentAmount: number | null;
  valuationDate: string | null;
  valuations: ValuationDto[];
}

export interface LiabilityDto {
  id: string;
  name: string;
  kind: LiabilityKind;
  ownerUserId: string | null;
  ownerName: string | null;
  isActive: boolean;
  currentAmount: number | null;
  valuationDate: string | null;
  valuations: ValuationDto[];
}

export interface ReferencedItemDto {
  source: string;
  sourceId: string | null;
  name: string;
  amount: number;
  referenceDate: string | null;
  note: string;
}

export interface NetWorthEvolutionPointDto {
  referenceDate: string;
  assets: number;
  liabilities: number;
  netWorth: number;
}

export interface NetWorthOverviewDto {
  asOf: string;
  hasData: boolean;
  indicatorsPartial: boolean;
  totalAssets: number | null;
  totalLiabilities: number | null;
  netWorth: number | null;
  bankCash: number | null;
  investments: number | null;
  manualAssets: number;
  referencedAssets: ReferencedItemDto[];
  assets: PatrimonialAssetDto[];
  liabilities: LiabilityDto[];
  evolution: NetWorthEvolutionPointDto[];
  notes: string[];
}

export interface NetWorthReportSectionDto {
  available: boolean;
  note: string;
  totalAssets: number | null;
  totalLiabilities: number | null;
  netWorth: number | null;
  bankCash: number | null;
  investments: number | null;
}

export interface GoalProgressDto {
  id: string;
  referenceDate: string;
  amount: number | null;
  completed: boolean;
  note: string | null;
}

export interface GoalDto {
  id: string;
  name: string;
  kind: GoalKind;
  metric: GoalMetric;
  status: GoalStatus;
  recurrence: GoalRecurrence;
  year: number;
  targetAmount: number | null;
  targetDate: string | null;
  linkedAssetId: string | null;
  linkedAssetName: string | null;
  linkedLiabilityId: string | null;
  linkedLiabilityName: string | null;
  targetConfirmed: boolean;
  notes: string | null;
  isActive: boolean;
  automatic: boolean;
  hasSufficientData: boolean;
  currentAmount: number | null;
  progressPercent: number | null;
  met: boolean;
  trackingState: GoalTrackingState;
  progressNote: string;
  progressEntries: GoalProgressDto[];
}

export interface GoalOverviewDto {
  year: number;
  month: number;
  hasGoals: boolean;
  activeCount: number;
  completedCount: number;
  automaticCount: number;
  goals: GoalDto[];
  notes: string[];
}

export interface GoalsReportSectionDto {
  available: boolean;
  note: string;
  activeCount: number;
  completedCount: number;
  goals: GoalDto[];
}

export interface BackupDto {
  fileName: string;
  sizeBytes: number;
  createdAt: string;
  documentCount: number;
}

export interface ApiError {
  message: string;
  errors?: Record<string, string[]>;
}
