using FamilyFinance.Core.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace FamilyFinance.Infrastructure.Persistence.Configurations;

public sealed class ExpenseLabelConfiguration : IEntityTypeConfiguration<ExpenseLabel>
{
    public void Configure(EntityTypeBuilder<ExpenseLabel> builder)
    {
        builder.ToTable("expense_labels");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Name).HasMaxLength(40).IsRequired();
        builder.Property(x => x.Description).HasMaxLength(280).IsRequired();
        builder.HasIndex(x => new { x.WorkspaceId, x.Name }).IsUnique();
        builder.HasOne<FinancialWorkspace>().WithMany().HasForeignKey(x => x.WorkspaceId);
    }
}

public sealed class TransactionExpenseLabelConfiguration : IEntityTypeConfiguration<TransactionExpenseLabel>
{
    public void Configure(EntityTypeBuilder<TransactionExpenseLabel> builder)
    {
        builder.ToTable("transaction_expense_labels");
        builder.HasKey(x => new { x.TransactionId, x.ExpenseLabelId });
        builder.HasIndex(x => x.WorkspaceId);
        builder.HasIndex(x => x.ExpenseLabelId);
        builder.HasOne<Transaction>().WithMany().HasForeignKey(x => x.TransactionId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<ExpenseLabel>().WithMany().HasForeignKey(x => x.ExpenseLabelId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<FinancialWorkspace>().WithMany().HasForeignKey(x => x.WorkspaceId);
    }
}
