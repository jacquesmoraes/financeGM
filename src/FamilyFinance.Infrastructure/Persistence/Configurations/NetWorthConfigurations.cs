using FamilyFinance.Core.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace FamilyFinance.Infrastructure.Persistence.Configurations;

public sealed class PatrimonialAssetConfiguration : IEntityTypeConfiguration<PatrimonialAsset>
{
    public void Configure(EntityTypeBuilder<PatrimonialAsset> builder)
    {
        builder.ToTable("patrimonial_assets");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Name).HasMaxLength(160).IsRequired();
        builder.Property(x => x.Kind).HasConversion<string>().HasMaxLength(32);
        builder.HasIndex(x => new { x.WorkspaceId, x.Name });
        builder.HasOne<FinancialWorkspace>().WithMany().HasForeignKey(x => x.WorkspaceId);
        builder.HasMany(x => x.Valuations).WithOne(x => x.Asset).HasForeignKey(x => x.AssetId).OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class AssetValuationConfiguration : IEntityTypeConfiguration<AssetValuation>
{
    public void Configure(EntityTypeBuilder<AssetValuation> builder)
    {
        builder.ToTable("asset_valuations");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Amount).HasPrecision(18, 2);
        builder.Property(x => x.Note).HasMaxLength(240);
        builder.HasIndex(x => new { x.AssetId, x.ReferenceDate }).IsUnique();
        builder.HasOne<FinancialWorkspace>().WithMany().HasForeignKey(x => x.WorkspaceId);
    }
}

public sealed class LiabilityConfiguration : IEntityTypeConfiguration<Liability>
{
    public void Configure(EntityTypeBuilder<Liability> builder)
    {
        builder.ToTable("liabilities");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Name).HasMaxLength(160).IsRequired();
        builder.Property(x => x.Kind).HasConversion<string>().HasMaxLength(32);
        builder.HasIndex(x => new { x.WorkspaceId, x.Name });
        builder.HasOne<FinancialWorkspace>().WithMany().HasForeignKey(x => x.WorkspaceId);
        builder.HasMany(x => x.Valuations).WithOne(x => x.Liability).HasForeignKey(x => x.LiabilityId).OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class LiabilityValuationConfiguration : IEntityTypeConfiguration<LiabilityValuation>
{
    public void Configure(EntityTypeBuilder<LiabilityValuation> builder)
    {
        builder.ToTable("liability_valuations");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Amount).HasPrecision(18, 2);
        builder.Property(x => x.Note).HasMaxLength(240);
        builder.HasIndex(x => new { x.LiabilityId, x.ReferenceDate }).IsUnique();
        builder.HasOne<FinancialWorkspace>().WithMany().HasForeignKey(x => x.WorkspaceId);
    }
}
