using FamilyFinance.Core.Entities;
using FamilyFinance.Core.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace FamilyFinance.Infrastructure.Persistence.Configurations;

public sealed class CategoryConfiguration : IEntityTypeConfiguration<Category>
{
    public void Configure(EntityTypeBuilder<Category> builder)
    {
        builder.ToTable("categories");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Name).HasMaxLength(120).IsRequired();
        builder.HasIndex(x => new { x.WorkspaceId, x.ParentId, x.Name });
        builder.HasOne(x => x.Parent).WithMany(x => x.Children).HasForeignKey(x => x.ParentId);
    }
}

public sealed class CategorizationRuleConfiguration : IEntityTypeConfiguration<CategorizationRule>
{
    public void Configure(EntityTypeBuilder<CategorizationRule> builder)
    {
        builder.ToTable("categorization_rules");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Pattern).HasMaxLength(240).IsRequired();
        builder.Property(x => x.MatchType).HasConversion<string>().HasMaxLength(32);
        builder.Property(x => x.KindOverride).HasConversion<string>().HasMaxLength(32);
        builder.HasOne(x => x.Category).WithMany().HasForeignKey(x => x.CategoryId);
        builder.HasIndex(x => new { x.WorkspaceId, x.IsActive, x.Priority });
    }
}

public sealed class MerchantConfiguration : IEntityTypeConfiguration<Merchant>
{
    public void Configure(EntityTypeBuilder<Merchant> builder)
    {
        builder.ToTable("merchants");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Name).HasMaxLength(240).IsRequired();
        builder.Property(x => x.NormalizedName).HasMaxLength(240).IsRequired();
        builder.Property(x => x.Origin).HasConversion<string>().HasMaxLength(16);
        builder.HasIndex(x => new { x.WorkspaceId, x.NormalizedName }).IsUnique();
        builder.HasOne(x => x.Category).WithMany().HasForeignKey(x => x.CategoryId);
    }
}

public sealed class TransactionReconciliationConfiguration : IEntityTypeConfiguration<TransactionReconciliation>
{
    public void Configure(EntityTypeBuilder<TransactionReconciliation> builder)
    {
        builder.ToTable("transaction_reconciliations");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Kind).HasConversion<string>().HasMaxLength(32);
        builder.Property(x => x.Status).HasConversion<string>().HasMaxLength(32);
        builder.Property(x => x.Confidence).HasPrecision(5, 4);
        builder.Property(x => x.Amount).HasPrecision(18, 2);
        builder.Property(x => x.LeftPreviousKind).HasConversion<string>().HasMaxLength(32);
        builder.Property(x => x.RightPreviousKind).HasConversion<string>().HasMaxLength(32);
        builder.Property(x => x.LeftPreviousReviewStatus).HasConversion<string>().HasMaxLength(32);
        builder.Property(x => x.RightPreviousReviewStatus).HasConversion<string>().HasMaxLength(32);
        builder.HasIndex(x => new { x.WorkspaceId, x.Status });
        builder.HasIndex(x => new { x.LeftTransactionId, x.RightTransactionId }).IsUnique();
    }
}
