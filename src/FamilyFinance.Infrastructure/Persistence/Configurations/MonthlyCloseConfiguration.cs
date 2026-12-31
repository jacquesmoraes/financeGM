using FamilyFinance.Core.Entities;
using FamilyFinance.Core.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace FamilyFinance.Infrastructure.Persistence.Configurations;

public sealed class MonthlyCloseConfiguration : IEntityTypeConfiguration<MonthlyClose>
{
    public void Configure(EntityTypeBuilder<MonthlyClose> builder)
    {
        builder.ToTable("monthly_closes");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.CompetenceMonth).HasMaxLength(7).IsRequired();
        builder.Property(x => x.Status).HasConversion<string>().HasMaxLength(16);
        builder.HasIndex(x => new { x.WorkspaceId, x.CompetenceMonth }).IsUnique();
        builder.HasOne<FinancialWorkspace>().WithMany().HasForeignKey(x => x.WorkspaceId);
    }
}

public sealed class MonthlyExpectedSourceConfiguration : IEntityTypeConfiguration<MonthlyExpectedSource>
{
    public void Configure(EntityTypeBuilder<MonthlyExpectedSource> builder)
    {
        builder.ToTable("monthly_expected_sources");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.CompetenceMonth).HasMaxLength(7).IsRequired();
        builder.Property(x => x.SourceKey).HasMaxLength(80).IsRequired();
        builder.Property(x => x.TargetName).HasMaxLength(160).IsRequired();
        builder.Property(x => x.DocumentType).HasConversion<string>().HasMaxLength(40);
        builder.HasIndex(x => new { x.WorkspaceId, x.CompetenceMonth, x.SourceKey }).IsUnique();
        builder.HasOne<FinancialWorkspace>().WithMany().HasForeignKey(x => x.WorkspaceId);
    }
}

public sealed class MonthlyCoverageConfirmationConfiguration : IEntityTypeConfiguration<MonthlyCoverageConfirmation>
{
    public void Configure(EntityTypeBuilder<MonthlyCoverageConfirmation> builder)
    {
        builder.ToTable("monthly_coverage_confirmations");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.CompetenceMonth).HasMaxLength(7).IsRequired();
        builder.Property(x => x.SourceKey).HasMaxLength(80).IsRequired();
        builder.Property(x => x.DocumentType).HasConversion<string>().HasMaxLength(40);
        builder.Property(x => x.Kind).HasConversion<string>().HasMaxLength(40);
        builder.Property(x => x.Reason).HasMaxLength(400).IsRequired();
        builder.HasIndex(x => new { x.WorkspaceId, x.CompetenceMonth, x.SourceKey }).IsUnique();
        builder.HasIndex(x => x.ImportedDocumentId);
        builder.HasOne<FinancialWorkspace>().WithMany().HasForeignKey(x => x.WorkspaceId);
    }
}
