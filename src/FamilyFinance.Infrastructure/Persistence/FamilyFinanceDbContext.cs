using FamilyFinance.Application.Abstractions;
using FamilyFinance.Core.Entities;
using FamilyFinance.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace FamilyFinance.Infrastructure.Persistence;

public class FamilyFinanceDbContext : IdentityDbContext<ApplicationUser, IdentityRole<Guid>, Guid>, IAppDbContext
{
    private readonly IWorkspaceContext _workspaceContext;

    public FamilyFinanceDbContext(
        DbContextOptions<FamilyFinanceDbContext> options,
        IWorkspaceContext workspaceContext)
        : base(options)
    {
        _workspaceContext = workspaceContext;
    }

    public DbSet<FinancialWorkspace> Workspaces => Set<FinancialWorkspace>();
    public DbSet<WorkspaceMember> WorkspaceMembers => Set<WorkspaceMember>();
    public DbSet<WorkspaceInvitation> WorkspaceInvitations => Set<WorkspaceInvitation>();
    public DbSet<FinancialInstitution> Institutions => Set<FinancialInstitution>();
    public DbSet<FinancialAccount> Accounts => Set<FinancialAccount>();
    public DbSet<CreditCard> CreditCards => Set<CreditCard>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();
    public DbSet<ImportBatch> ImportBatches => Set<ImportBatch>();
    public DbSet<ImportedDocument> ImportedDocuments => Set<ImportedDocument>();
    public DbSet<ImportRecord> ImportRecords => Set<ImportRecord>();
    public DbSet<Transaction> Transactions => Set<Transaction>();
    public DbSet<Category> Categories => Set<Category>();
    public DbSet<CategorizationRule> CategorizationRules => Set<CategorizationRule>();
    public DbSet<Merchant> Merchants => Set<Merchant>();
    public DbSet<TransactionReconciliation> TransactionReconciliations => Set<TransactionReconciliation>();
    public DbSet<CreditCardInvoice> CreditCardInvoices => Set<CreditCardInvoice>();
    public DbSet<InvoicePaymentAllocation> InvoicePaymentAllocations => Set<InvoicePaymentAllocation>();
    public DbSet<InstallmentPlan> InstallmentPlans => Set<InstallmentPlan>();
    public DbSet<Installment> Installments => Set<Installment>();
    public DbSet<MonthlyClose> MonthlyCloses => Set<MonthlyClose>();
    public DbSet<MonthlyExpectedSource> MonthlyExpectedSources => Set<MonthlyExpectedSource>();
    public DbSet<MonthlyCoverageConfirmation> MonthlyCoverageConfirmations => Set<MonthlyCoverageConfirmation>();
    public DbSet<MonthlyBudget> MonthlyBudgets => Set<MonthlyBudget>();
    public DbSet<BudgetCategoryLimit> BudgetCategoryLimits => Set<BudgetCategoryLimit>();
    public DbSet<AnnualBudget> AnnualBudgets => Set<AnnualBudget>();
    public DbSet<InvestmentAsset> InvestmentAssets => Set<InvestmentAsset>();
    public DbSet<InvestmentPosition> InvestmentPositions => Set<InvestmentPosition>();
    public DbSet<InvestmentPositionSnapshot> InvestmentPositionSnapshots => Set<InvestmentPositionSnapshot>();
    public DbSet<InvestmentTransaction> InvestmentTransactions => Set<InvestmentTransaction>();
    public DbSet<PatrimonialAsset> PatrimonialAssets => Set<PatrimonialAsset>();
    public DbSet<AssetValuation> AssetValuations => Set<AssetValuation>();
    public DbSet<Liability> Liabilities => Set<Liability>();
    public DbSet<LiabilityValuation> LiabilityValuations => Set<LiabilityValuation>();
    public DbSet<FinancialGoal> FinancialGoals => Set<FinancialGoal>();
    public DbSet<GoalProgress> GoalProgressEntries => Set<GoalProgress>();
    public DbSet<ExpenseLabel> ExpenseLabels => Set<ExpenseLabel>();
    public DbSet<TransactionExpenseLabel> TransactionExpenseLabels => Set<TransactionExpenseLabel>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);
        builder.ApplyConfigurationsFromAssembly(typeof(FamilyFinanceDbContext).Assembly);

        builder.Entity<FinancialWorkspace>().HasQueryFilter(x =>
            _workspaceContext.WorkspaceId != null && x.Id == _workspaceContext.WorkspaceId);

        builder.Entity<WorkspaceMember>().HasQueryFilter(x =>
            _workspaceContext.WorkspaceId != null && x.WorkspaceId == _workspaceContext.WorkspaceId);

        builder.Entity<WorkspaceInvitation>().HasQueryFilter(x =>
            _workspaceContext.WorkspaceId != null && x.WorkspaceId == _workspaceContext.WorkspaceId);

        builder.Entity<FinancialInstitution>().HasQueryFilter(x =>
            _workspaceContext.WorkspaceId != null && x.WorkspaceId == _workspaceContext.WorkspaceId);

        builder.Entity<FinancialAccount>().HasQueryFilter(x =>
            _workspaceContext.WorkspaceId != null && x.WorkspaceId == _workspaceContext.WorkspaceId);

        builder.Entity<CreditCard>().HasQueryFilter(x =>
            _workspaceContext.WorkspaceId != null && x.WorkspaceId == _workspaceContext.WorkspaceId);

        builder.Entity<AuditLog>().HasQueryFilter(x =>
            _workspaceContext.WorkspaceId != null && x.WorkspaceId == _workspaceContext.WorkspaceId);

        builder.Entity<ImportBatch>().HasQueryFilter(x =>
            _workspaceContext.WorkspaceId != null && x.WorkspaceId == _workspaceContext.WorkspaceId);

        builder.Entity<ImportedDocument>().HasQueryFilter(x =>
            _workspaceContext.WorkspaceId != null && x.WorkspaceId == _workspaceContext.WorkspaceId);

        builder.Entity<ImportRecord>().HasQueryFilter(x =>
            _workspaceContext.WorkspaceId != null && x.WorkspaceId == _workspaceContext.WorkspaceId);

        builder.Entity<Transaction>().HasQueryFilter(x =>
            _workspaceContext.WorkspaceId != null && x.WorkspaceId == _workspaceContext.WorkspaceId);

        builder.Entity<Category>().HasQueryFilter(x =>
            _workspaceContext.WorkspaceId != null && x.WorkspaceId == _workspaceContext.WorkspaceId);

        builder.Entity<CategorizationRule>().HasQueryFilter(x =>
            _workspaceContext.WorkspaceId != null && x.WorkspaceId == _workspaceContext.WorkspaceId);

        builder.Entity<Merchant>().HasQueryFilter(x =>
            _workspaceContext.WorkspaceId != null && x.WorkspaceId == _workspaceContext.WorkspaceId);

        builder.Entity<TransactionReconciliation>().HasQueryFilter(x =>
            _workspaceContext.WorkspaceId != null && x.WorkspaceId == _workspaceContext.WorkspaceId);

        builder.Entity<CreditCardInvoice>().HasQueryFilter(x =>
            _workspaceContext.WorkspaceId != null && x.WorkspaceId == _workspaceContext.WorkspaceId);

        builder.Entity<InvoicePaymentAllocation>().HasQueryFilter(x =>
            _workspaceContext.WorkspaceId != null && x.WorkspaceId == _workspaceContext.WorkspaceId);

        builder.Entity<InstallmentPlan>().HasQueryFilter(x =>
            _workspaceContext.WorkspaceId != null && x.WorkspaceId == _workspaceContext.WorkspaceId);

        builder.Entity<Installment>().HasQueryFilter(x =>
            _workspaceContext.WorkspaceId != null && x.WorkspaceId == _workspaceContext.WorkspaceId);

        builder.Entity<MonthlyClose>().HasQueryFilter(x =>
            _workspaceContext.WorkspaceId != null && x.WorkspaceId == _workspaceContext.WorkspaceId);

        builder.Entity<MonthlyExpectedSource>().HasQueryFilter(x =>
            _workspaceContext.WorkspaceId != null && x.WorkspaceId == _workspaceContext.WorkspaceId);

        builder.Entity<MonthlyCoverageConfirmation>().HasQueryFilter(x =>
            _workspaceContext.WorkspaceId != null && x.WorkspaceId == _workspaceContext.WorkspaceId);

        builder.Entity<MonthlyBudget>().HasQueryFilter(x =>
            _workspaceContext.WorkspaceId != null && x.WorkspaceId == _workspaceContext.WorkspaceId);

        builder.Entity<BudgetCategoryLimit>().HasQueryFilter(x =>
            _workspaceContext.WorkspaceId != null && x.WorkspaceId == _workspaceContext.WorkspaceId);

        builder.Entity<AnnualBudget>().HasQueryFilter(x =>
            _workspaceContext.WorkspaceId != null && x.WorkspaceId == _workspaceContext.WorkspaceId);

        builder.Entity<InvestmentAsset>().HasQueryFilter(x =>
            _workspaceContext.WorkspaceId != null && x.WorkspaceId == _workspaceContext.WorkspaceId);

        builder.Entity<InvestmentPosition>().HasQueryFilter(x =>
            _workspaceContext.WorkspaceId != null && x.WorkspaceId == _workspaceContext.WorkspaceId);

        builder.Entity<InvestmentPositionSnapshot>().HasQueryFilter(x =>
            _workspaceContext.WorkspaceId != null && x.WorkspaceId == _workspaceContext.WorkspaceId);

        builder.Entity<InvestmentTransaction>().HasQueryFilter(x =>
            _workspaceContext.WorkspaceId != null && x.WorkspaceId == _workspaceContext.WorkspaceId);

        builder.Entity<PatrimonialAsset>().HasQueryFilter(x =>
            _workspaceContext.WorkspaceId != null && x.WorkspaceId == _workspaceContext.WorkspaceId);

        builder.Entity<AssetValuation>().HasQueryFilter(x =>
            _workspaceContext.WorkspaceId != null && x.WorkspaceId == _workspaceContext.WorkspaceId);

        builder.Entity<Liability>().HasQueryFilter(x =>
            _workspaceContext.WorkspaceId != null && x.WorkspaceId == _workspaceContext.WorkspaceId);

        builder.Entity<LiabilityValuation>().HasQueryFilter(x =>
            _workspaceContext.WorkspaceId != null && x.WorkspaceId == _workspaceContext.WorkspaceId);

        builder.Entity<FinancialGoal>().HasQueryFilter(x =>
            _workspaceContext.WorkspaceId != null && x.WorkspaceId == _workspaceContext.WorkspaceId);

        builder.Entity<GoalProgress>().HasQueryFilter(x =>
            _workspaceContext.WorkspaceId != null && x.WorkspaceId == _workspaceContext.WorkspaceId);

        builder.Entity<ExpenseLabel>().HasQueryFilter(x =>
            _workspaceContext.WorkspaceId != null && x.WorkspaceId == _workspaceContext.WorkspaceId);

        builder.Entity<TransactionExpenseLabel>().HasQueryFilter(x =>
            _workspaceContext.WorkspaceId != null && x.WorkspaceId == _workspaceContext.WorkspaceId);
    }

    public async Task ExecuteInTransactionAsync(Func<CancellationToken, Task> action, CancellationToken cancellationToken = default)
    {
        await using var transaction = await Database.BeginTransactionAsync(cancellationToken);
        try
        {
            await action(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        catch
        {
            await transaction.RollbackAsync(cancellationToken);
            throw;
        }
    }

    public async Task AcquireWorkspaceImportLockAsync(CancellationToken cancellationToken = default)
    {
        if (_workspaceContext.WorkspaceId is not Guid workspaceId)
        {
            throw new InvalidOperationException("Workspace não selecionado.");
        }

        var lockKey = workspaceId.ToString();
        await Database.ExecuteSqlInterpolatedAsync(
            $"SELECT pg_advisory_xact_lock(hashtextextended({lockKey}, 0))",
            cancellationToken);
    }
}
