using FamilyFinance.Core.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace FamilyFinance.Infrastructure.Persistence.Configurations;

public sealed class FinancialGoalConfiguration : IEntityTypeConfiguration<FinancialGoal>
{
    public void Configure(EntityTypeBuilder<FinancialGoal> builder)
    {
        builder.ToTable("financial_goals");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Name).HasMaxLength(200).IsRequired();
        builder.Property(x => x.Kind).HasConversion<string>().HasMaxLength(32);
        builder.Property(x => x.Metric).HasConversion<string>().HasMaxLength(32);
        builder.Property(x => x.Status).HasConversion<string>().HasMaxLength(32);
        builder.Property(x => x.Recurrence).HasConversion<string>().HasMaxLength(32);
        builder.Property(x => x.TargetAmount).HasPrecision(18, 2);
        builder.Property(x => x.Notes).HasMaxLength(400);
        builder.HasIndex(x => new { x.WorkspaceId, x.Year, x.Name });
        builder.HasOne<FinancialWorkspace>().WithMany().HasForeignKey(x => x.WorkspaceId);
        builder.HasOne<PatrimonialAsset>().WithMany().HasForeignKey(x => x.LinkedAssetId).OnDelete(DeleteBehavior.SetNull);
        builder.HasOne<Liability>().WithMany().HasForeignKey(x => x.LinkedLiabilityId).OnDelete(DeleteBehavior.SetNull);
        builder.HasMany(x => x.ProgressEntries).WithOne(x => x.Goal).HasForeignKey(x => x.GoalId).OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class GoalProgressConfiguration : IEntityTypeConfiguration<GoalProgress>
{
    public void Configure(EntityTypeBuilder<GoalProgress> builder)
    {
        builder.ToTable("goal_progress");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Amount).HasPrecision(18, 2);
        builder.Property(x => x.Note).HasMaxLength(240);
        builder.HasIndex(x => new { x.GoalId, x.ReferenceDate }).IsUnique();
        builder.HasOne<FinancialWorkspace>().WithMany().HasForeignKey(x => x.WorkspaceId);
    }
}
