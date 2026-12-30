using FamilyFinance.Core.Entities;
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
