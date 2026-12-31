using FamilyFinance.Core.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace FamilyFinance.Infrastructure.Persistence.Configurations;

public sealed class InvestmentAssetConfiguration : IEntityTypeConfiguration<InvestmentAsset>
{
    public void Configure(EntityTypeBuilder<InvestmentAsset> builder)
    {
        builder.ToTable("investment_assets");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Name).HasMaxLength(240).IsRequired();
        builder.Property(x => x.AssetClass).HasMaxLength(120).IsRequired();
        builder.HasIndex(x => new { x.WorkspaceId, x.AccountId, x.Name }).IsUnique();
        builder.HasOne<FinancialWorkspace>().WithMany().HasForeignKey(x => x.WorkspaceId);
        builder.HasOne(x => x.Account).WithMany().HasForeignKey(x => x.AccountId);
        builder.HasOne<FinancialInstitution>().WithMany().HasForeignKey(x => x.InstitutionId);
        builder.HasMany(x => x.Positions).WithOne(x => x.Asset).HasForeignKey(x => x.AssetId);
    }
}

public sealed class InvestmentPositionConfiguration : IEntityTypeConfiguration<InvestmentPosition>
{
    public void Configure(EntityTypeBuilder<InvestmentPosition> builder)
    {
        builder.ToTable("investment_positions");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Quantity).HasPrecision(18, 6);
        builder.Property(x => x.AppliedAmount).HasPrecision(18, 2);
        builder.Property(x => x.MarketValue).HasPrecision(18, 2);
        builder.Property(x => x.NetAmount).HasPrecision(18, 2);
        builder.Property(x => x.AllocationPercent).HasPrecision(9, 4);
        builder.Property(x => x.IsReversed).HasDefaultValue(false);
        builder.HasIndex(x => new { x.WorkspaceId, x.ReferenceDate });
        builder.HasIndex(x => x.ImportBatchId);
        builder.HasIndex(x => x.ImportRecordId);
        builder.HasIndex(x => x.SnapshotId);
        builder.HasOne<FinancialWorkspace>().WithMany().HasForeignKey(x => x.WorkspaceId);
        builder.HasOne<FinancialAccount>().WithMany().HasForeignKey(x => x.AccountId);
        builder.HasOne(x => x.Snapshot).WithMany(x => x.Positions).HasForeignKey(x => x.SnapshotId);
    }
}

public sealed class InvestmentPositionSnapshotConfiguration : IEntityTypeConfiguration<InvestmentPositionSnapshot>
{
    public void Configure(EntityTypeBuilder<InvestmentPositionSnapshot> builder)
    {
        builder.ToTable("investment_position_snapshots");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Completeness).HasConversion<string>().HasMaxLength(40);
        builder.Property(x => x.CompletenessValidationReason).HasMaxLength(400);
        builder.Property(x => x.CompletenessValidationEvidence).HasMaxLength(400);
        builder.Property(x => x.IsCurrent).HasDefaultValue(true);
        builder.Property(x => x.IsReversed).HasDefaultValue(false);
        builder.HasIndex(x => new { x.WorkspaceId, x.AccountId, x.ReferenceDate })
            .IsUnique()
            .HasFilter("\"IsCurrent\" = TRUE AND \"IsReversed\" = FALSE");
        builder.HasIndex(x => new { x.WorkspaceId, x.AccountId, x.ReferenceDate, x.IsCurrent });
        builder.HasIndex(x => x.ImportBatchId);
        builder.HasOne<FinancialWorkspace>().WithMany().HasForeignKey(x => x.WorkspaceId);
        builder.HasOne<FinancialAccount>().WithMany().HasForeignKey(x => x.AccountId);
    }
}

public sealed class InvestmentTransactionConfiguration : IEntityTypeConfiguration<InvestmentTransaction>
{
    public void Configure(EntityTypeBuilder<InvestmentTransaction> builder)
    {
        builder.ToTable("investment_transactions");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Amount).HasPrecision(18, 2);
        builder.Property(x => x.Direction).HasConversion<string>().HasMaxLength(16);
        builder.Property(x => x.Kind).HasConversion<string>().HasMaxLength(32);
        builder.Property(x => x.Description).HasMaxLength(500).IsRequired();
        builder.Property(x => x.IsReversed).HasDefaultValue(false);
        builder.HasIndex(x => new { x.WorkspaceId, x.TransactionDate });
        builder.HasIndex(x => x.ImportBatchId);
        builder.HasIndex(x => x.TransactionId);
        builder.HasOne<FinancialWorkspace>().WithMany().HasForeignKey(x => x.WorkspaceId);
        builder.HasOne<FinancialAccount>().WithMany().HasForeignKey(x => x.AccountId);
    }
}
