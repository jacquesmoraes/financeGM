using FamilyFinance.Core.Entities;
using FamilyFinance.Core.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace FamilyFinance.Infrastructure.Persistence.Configurations;

public sealed class ImportBatchConfiguration : IEntityTypeConfiguration<ImportBatch>
{
    public void Configure(EntityTypeBuilder<ImportBatch> builder)
    {
        builder.ToTable("import_batches");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Status).HasConversion<string>().HasMaxLength(32);
        builder.Property(x => x.UpdatedAt).IsConcurrencyToken();
        builder.HasIndex(x => new { x.WorkspaceId, x.CreatedAt });
        builder.HasOne(x => x.Workspace).WithMany().HasForeignKey(x => x.WorkspaceId);
        builder.HasMany(x => x.Documents).WithOne(x => x.ImportBatch).HasForeignKey(x => x.ImportBatchId);
    }
}

public sealed class ImportedDocumentConfiguration : IEntityTypeConfiguration<ImportedDocument>
{
    public void Configure(EntityTypeBuilder<ImportedDocument> builder)
    {
        builder.ToTable("imported_documents");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.OriginalFileName).HasMaxLength(260).IsRequired();
        builder.Property(x => x.ContentType).HasMaxLength(120).IsRequired();
        builder.Property(x => x.StoragePath).HasMaxLength(500).IsRequired();
        builder.Property(x => x.Sha256).HasMaxLength(64).IsRequired();
        builder.Property(x => x.Format).HasConversion<string>().HasMaxLength(16);
        builder.Property(x => x.DocumentType).HasConversion<string>().HasMaxLength(40);
        builder.Property(x => x.ParserId).HasMaxLength(80);
        builder.Property(x => x.LayoutVersion).HasMaxLength(40);
        builder.Property(x => x.DetectionConfidence).HasPrecision(5, 4);
        builder.Property(x => x.DetectedCsvHeaders).HasMaxLength(2000);
        builder.Property(x => x.CsvMappingJson).HasMaxLength(2000);
        builder.Property(x => x.ExtractedTextPreview).HasMaxLength(4000);
        builder.Property(x => x.Notes).HasMaxLength(1000);
        builder.Property(x => x.OpeningBalance).HasPrecision(18, 2);
        builder.Property(x => x.ClosingBalance).HasPrecision(18, 2);
        builder.Property(x => x.AvailableBalance).HasPrecision(18, 2);
        builder.Property(x => x.MovementNet).HasPrecision(18, 2);
        builder.Property(x => x.ExpectedClosingBalance).HasPrecision(18, 2);
        builder.Property(x => x.BalanceDivergence).HasPrecision(18, 2);
        builder.Property(x => x.CoverageStartDate);
        builder.Property(x => x.CoverageEndDate);
        builder.Property(x => x.BalanceValidationStatus)
            .HasConversion<string>()
            .HasMaxLength(32)
            .HasDefaultValue(BalanceValidationStatus.NotProvided);
        builder.HasIndex(x => new { x.WorkspaceId, x.Sha256 });
        builder.HasMany(x => x.Records).WithOne(x => x.ImportedDocument).HasForeignKey(x => x.ImportedDocumentId);
    }
}

public sealed class ImportRecordConfiguration : IEntityTypeConfiguration<ImportRecord>
{
    public void Configure(EntityTypeBuilder<ImportRecord> builder)
    {
        builder.ToTable("import_records");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.ExternalId).HasMaxLength(80);
        builder.Property(x => x.CompetenceMonth).HasMaxLength(7).IsRequired();
        builder.Property(x => x.OriginalDescription).HasMaxLength(500).IsRequired();
        builder.Property(x => x.NormalizedDescription).HasMaxLength(500).IsRequired();
        builder.Property(x => x.Amount).HasPrecision(18, 2);
        builder.Property(x => x.Currency).HasMaxLength(3).IsRequired();
        builder.Property(x => x.Kind).HasConversion<string>().HasMaxLength(32);
        builder.Property(x => x.OriginalKind).HasConversion<string>().HasMaxLength(32);
        builder.Property(x => x.Direction).HasConversion<string>().HasMaxLength(16);
        builder.Property(x => x.Status).HasConversion<string>().HasMaxLength(32);
        builder.Property(x => x.Inconsistency).HasMaxLength(400);
        builder.Property(x => x.OmitReason).HasMaxLength(400);
        builder.Property(x => x.DuplicateReviewDecision)
            .HasConversion<string>()
            .HasMaxLength(32)
            .HasDefaultValue(DuplicateReviewDecision.None);
        builder.Property(x => x.ManualMatchDecision)
            .HasConversion<string>()
            .HasMaxLength(32)
            .HasDefaultValue(ManualMatchDecision.None);
        builder.Property(x => x.Fingerprint).HasMaxLength(64).IsRequired();
        builder.HasIndex(x => x.MatchedManualTransactionId);
        builder.Property(x => x.CategoryConfidence).HasPrecision(5, 4);
        builder.Property(x => x.CategorizationSource).HasConversion<string>().HasMaxLength(32);
        builder.Property(x => x.AssetClass).HasMaxLength(120);
        builder.Property(x => x.Quantity).HasPrecision(18, 6);
        builder.Property(x => x.AppliedAmount).HasPrecision(18, 2);
        builder.Property(x => x.NetAmount).HasPrecision(18, 2);
        builder.Property(x => x.AllocationPercent).HasPrecision(9, 4);
        builder.HasIndex(x => new { x.WorkspaceId, x.Fingerprint });
    }
}

public sealed class TransactionConfiguration : IEntityTypeConfiguration<Transaction>
{
    public void Configure(EntityTypeBuilder<Transaction> builder)
    {
        builder.ToTable("transactions");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.ExternalId).HasMaxLength(80);
        builder.Property(x => x.CompetenceMonth).HasMaxLength(7).IsRequired();
        builder.Property(x => x.OriginalDescription).HasMaxLength(500).IsRequired();
        builder.Property(x => x.NormalizedDescription).HasMaxLength(500).IsRequired();
        builder.Property(x => x.Amount).HasPrecision(18, 2);
        builder.Property(x => x.Currency).HasMaxLength(3).IsRequired();
        builder.Property(x => x.Kind).HasConversion<string>().HasMaxLength(32);
        builder.Property(x => x.OriginalKind).HasConversion<string>().HasMaxLength(32);
        builder.Property(x => x.ManualKind).HasDefaultValue(false);
        builder.Property(x => x.Direction).HasConversion<string>().HasMaxLength(16);
        builder.Property(x => x.ReviewStatus).HasConversion<string>().HasMaxLength(32);
        builder.Property(x => x.Fingerprint).HasMaxLength(64).IsRequired();
        builder.Property(x => x.CategoryConfidence).HasPrecision(5, 4);
        builder.Property(x => x.CategorizationSource).HasConversion<string>().HasMaxLength(32);
        builder.Property(x => x.IsReversed).HasDefaultValue(false);
        builder.Property(x => x.IsManual).HasDefaultValue(false);
        builder.Property(x => x.UserNote).HasMaxLength(500);
        builder.Property(x => x.AwaitingStatement).HasDefaultValue(false);
        builder.HasIndex(x => new { x.WorkspaceId, x.IsReversed });
        builder.HasIndex(x => new { x.WorkspaceId, x.TransactionDate });
        builder.HasIndex(x => new { x.WorkspaceId, x.Fingerprint });
        builder.HasIndex(x => x.ImportBatchId);
        builder.HasIndex(x => x.SettledInvoiceId);
        builder.HasOne(x => x.Workspace).WithMany().HasForeignKey(x => x.WorkspaceId);
    }
}
