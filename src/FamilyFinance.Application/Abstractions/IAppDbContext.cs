using FamilyFinance.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace FamilyFinance.Application.Abstractions;

public interface IAppDbContext
{
    DbSet<FinancialWorkspace> Workspaces { get; }
    DbSet<WorkspaceMember> WorkspaceMembers { get; }
    DbSet<WorkspaceInvitation> WorkspaceInvitations { get; }
    DbSet<FinancialInstitution> Institutions { get; }
    DbSet<FinancialAccount> Accounts { get; }
    DbSet<CreditCard> CreditCards { get; }
    DbSet<AuditLog> AuditLogs { get; }
    DbSet<RefreshToken> RefreshTokens { get; }
    DbSet<ImportBatch> ImportBatches { get; }
    DbSet<ImportedDocument> ImportedDocuments { get; }
    DbSet<ImportRecord> ImportRecords { get; }
    DbSet<Transaction> Transactions { get; }
    DbSet<Category> Categories { get; }
    DbSet<CategorizationRule> CategorizationRules { get; }
    DbSet<Merchant> Merchants { get; }
    DbSet<TransactionReconciliation> TransactionReconciliations { get; }
    DbSet<CreditCardInvoice> CreditCardInvoices { get; }
    DbSet<InvoicePaymentAllocation> InvoicePaymentAllocations { get; }
    DbSet<InstallmentPlan> InstallmentPlans { get; }
    DbSet<Installment> Installments { get; }
    DbSet<MonthlyClose> MonthlyCloses { get; }
    DbSet<MonthlyExpectedSource> MonthlyExpectedSources { get; }
    DbSet<MonthlyCoverageConfirmation> MonthlyCoverageConfirmations { get; }
    DbSet<MonthlyBudget> MonthlyBudgets { get; }
    DbSet<BudgetCategoryLimit> BudgetCategoryLimits { get; }
    DbSet<AnnualBudget> AnnualBudgets { get; }
    DbSet<InvestmentAsset> InvestmentAssets { get; }
    DbSet<InvestmentPosition> InvestmentPositions { get; }
    DbSet<InvestmentPositionSnapshot> InvestmentPositionSnapshots { get; }
    DbSet<InvestmentTransaction> InvestmentTransactions { get; }
    DbSet<PatrimonialAsset> PatrimonialAssets { get; }
    DbSet<AssetValuation> AssetValuations { get; }
    DbSet<Liability> Liabilities { get; }
    DbSet<LiabilityValuation> LiabilityValuations { get; }
    DbSet<FinancialGoal> FinancialGoals { get; }
    DbSet<GoalProgress> GoalProgressEntries { get; }
    DbSet<ExpenseLabel> ExpenseLabels { get; }
    DbSet<TransactionExpenseLabel> TransactionExpenseLabels { get; }

    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);

    Task ExecuteInTransactionAsync(Func<CancellationToken, Task> action, CancellationToken cancellationToken = default);

    Task AcquireWorkspaceImportLockAsync(CancellationToken cancellationToken = default);
}
