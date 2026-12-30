using FamilyFinance.Core.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace FamilyFinance.Infrastructure.Persistence.Configurations;

public sealed class CreditCardInvoiceConfiguration : IEntityTypeConfiguration<CreditCardInvoice>
{
    public void Configure(EntityTypeBuilder<CreditCardInvoice> builder)
    {
        builder.ToTable("credit_card_invoices");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.CompetenceMonth).HasMaxLength(7).IsRequired();
        builder.Property(x => x.TotalAmount).HasPrecision(18, 2);
        builder.Property(x => x.DeclaredTotal).HasPrecision(18, 2);
        builder.Property(x => x.PaidAmount).HasPrecision(18, 2);
        builder.Property(x => x.PreviousBalance).HasPrecision(18, 2);
        builder.Property(x => x.Status).HasConversion<string>().HasMaxLength(32);
        builder.HasIndex(x => new { x.CreditCardId, x.CompetenceMonth }).IsUnique();
        builder.HasOne<FinancialWorkspace>().WithMany().HasForeignKey(x => x.WorkspaceId);
        builder.HasOne(x => x.CreditCard).WithMany().HasForeignKey(x => x.CreditCardId);
    }
}

public sealed class InvoicePaymentAllocationConfiguration : IEntityTypeConfiguration<InvoicePaymentAllocation>
{
    public void Configure(EntityTypeBuilder<InvoicePaymentAllocation> builder)
    {
        builder.ToTable("invoice_payment_allocations");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Amount).HasPrecision(18, 2);
        builder.HasIndex(x => new { x.TransactionId, x.InvoiceId }).IsUnique();
        builder.HasIndex(x => x.InvoiceId);
        builder.HasOne<FinancialWorkspace>().WithMany().HasForeignKey(x => x.WorkspaceId);
        builder.HasOne<Transaction>().WithMany().HasForeignKey(x => x.TransactionId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<CreditCardInvoice>().WithMany().HasForeignKey(x => x.InvoiceId).OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class InstallmentPlanConfiguration : IEntityTypeConfiguration<InstallmentPlan>
{
    public void Configure(EntityTypeBuilder<InstallmentPlan> builder)
    {
        builder.ToTable("installment_plans");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Description).HasMaxLength(240).IsRequired();
        builder.Property(x => x.NormalizedDescription).HasMaxLength(240).IsRequired();
        builder.Property(x => x.InstallmentAmount).HasPrecision(18, 2);
        builder.Property(x => x.FirstCompetenceMonth).HasMaxLength(7);
        builder.HasIndex(x => new { x.CreditCardId, x.NormalizedDescription, x.TotalInstallments });
        builder.HasOne<FinancialWorkspace>().WithMany().HasForeignKey(x => x.WorkspaceId);
        builder.HasOne<CreditCard>().WithMany().HasForeignKey(x => x.CreditCardId);
        builder.HasMany(x => x.Installments).WithOne(x => x.Plan).HasForeignKey(x => x.InstallmentPlanId);
    }
}

public sealed class InstallmentConfiguration : IEntityTypeConfiguration<Installment>
{
    public void Configure(EntityTypeBuilder<Installment> builder)
    {
        builder.ToTable("installments");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.CompetenceMonth).HasMaxLength(7).IsRequired();
        builder.Property(x => x.Amount).HasPrecision(18, 2);
        builder.Property(x => x.Status).HasConversion<string>().HasMaxLength(16);
        builder.HasIndex(x => new { x.InstallmentPlanId, x.Number }).IsUnique();
        builder.HasOne<FinancialWorkspace>().WithMany().HasForeignKey(x => x.WorkspaceId);
        builder.HasOne<Transaction>().WithMany().HasForeignKey(x => x.PostedTransactionId);
    }
}
