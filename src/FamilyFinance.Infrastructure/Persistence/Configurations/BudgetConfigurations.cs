using FamilyFinance.Core.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace FamilyFinance.Infrastructure.Persistence.Configurations;

public sealed class MonthlyBudgetConfiguration : IEntityTypeConfiguration<MonthlyBudget>
{
    public void Configure(EntityTypeBuilder<MonthlyBudget> builder)
    {
        builder.ToTable("monthly_budgets");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.CompetenceMonth).HasMaxLength(7).IsRequired();
        builder.Property(x => x.FamilyExpenseLimit).HasPrecision(18, 2);
        builder.Property(x => x.MonthlyContributionTarget).HasPrecision(18, 2);
        builder.HasIndex(x => new { x.WorkspaceId, x.CompetenceMonth }).IsUnique();
        builder.HasOne<FinancialWorkspace>().WithMany().HasForeignKey(x => x.WorkspaceId);
        builder.HasMany(x => x.CategoryLimits).WithOne(x => x.MonthlyBudget).HasForeignKey(x => x.MonthlyBudgetId);
    }
}

public sealed class BudgetCategoryLimitConfiguration : IEntityTypeConfiguration<BudgetCategoryLimit>
{
    public void Configure(EntityTypeBuilder<BudgetCategoryLimit> builder)
    {
        builder.ToTable("budget_category_limits");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.LimitAmount).HasPrecision(18, 2);
        builder.HasIndex(x => new { x.MonthlyBudgetId, x.CategoryId }).IsUnique();
        builder.HasOne<FinancialWorkspace>().WithMany().HasForeignKey(x => x.WorkspaceId);
        builder.HasOne(x => x.Category).WithMany().HasForeignKey(x => x.CategoryId);
    }
}

public sealed class AnnualBudgetConfiguration : IEntityTypeConfiguration<AnnualBudget>
{
    public void Configure(EntityTypeBuilder<AnnualBudget> builder)
    {
        builder.ToTable("annual_budgets");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.AnnualContributionTarget).HasPrecision(18, 2);
        builder.HasIndex(x => new { x.WorkspaceId, x.Year }).IsUnique();
        builder.HasOne<FinancialWorkspace>().WithMany().HasForeignKey(x => x.WorkspaceId);
    }
}
