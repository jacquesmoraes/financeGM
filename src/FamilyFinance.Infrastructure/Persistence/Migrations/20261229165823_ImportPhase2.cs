using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FamilyFinance.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ImportPhase2 : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "import_batches",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    WorkspaceId = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedByUserId = table.Column<Guid>(type: "uuid", nullable: false),
                    Status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ConfirmedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ReversedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_import_batches", x => x.Id);
                    table.ForeignKey(
                        name: "FK_import_batches_workspaces_WorkspaceId",
                        column: x => x.WorkspaceId,
                        principalTable: "workspaces",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "transactions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    WorkspaceId = table.Column<Guid>(type: "uuid", nullable: false),
                    AccountId = table.Column<Guid>(type: "uuid", nullable: true),
                    CreditCardId = table.Column<Guid>(type: "uuid", nullable: true),
                    HolderUserId = table.Column<Guid>(type: "uuid", nullable: true),
                    ExternalId = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                    TransactionDate = table.Column<DateOnly>(type: "date", nullable: false),
                    PostedDate = table.Column<DateOnly>(type: "date", nullable: true),
                    CompetenceMonth = table.Column<string>(type: "character varying(7)", maxLength: 7, nullable: false),
                    OriginalDescription = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    NormalizedDescription = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    Amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    Currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    Kind = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    Direction = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    InstallmentNumber = table.Column<int>(type: "integer", nullable: true),
                    InstallmentTotal = table.Column<int>(type: "integer", nullable: true),
                    ImportedDocumentId = table.Column<Guid>(type: "uuid", nullable: true),
                    SourcePage = table.Column<int>(type: "integer", nullable: true),
                    ImportBatchId = table.Column<Guid>(type: "uuid", nullable: true),
                    ReviewStatus = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    Fingerprint = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_transactions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_transactions_workspaces_WorkspaceId",
                        column: x => x.WorkspaceId,
                        principalTable: "workspaces",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "imported_documents",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    WorkspaceId = table.Column<Guid>(type: "uuid", nullable: false),
                    ImportBatchId = table.Column<Guid>(type: "uuid", nullable: false),
                    InstitutionId = table.Column<Guid>(type: "uuid", nullable: true),
                    AccountId = table.Column<Guid>(type: "uuid", nullable: true),
                    CreditCardId = table.Column<Guid>(type: "uuid", nullable: true),
                    OriginalFileName = table.Column<string>(type: "character varying(260)", maxLength: 260, nullable: false),
                    ContentType = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    StoragePath = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    Sha256 = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    SizeBytes = table.Column<long>(type: "bigint", nullable: false),
                    Format = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    DocumentType = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    ParserId = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                    LayoutVersion = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    DetectionConfidence = table.Column<decimal>(type: "numeric(5,4)", precision: 5, scale: 4, nullable: false),
                    RequiresManualSelection = table.Column<bool>(type: "boolean", nullable: false),
                    RequiresOcr = table.Column<bool>(type: "boolean", nullable: false),
                    RequiresCsvMapping = table.Column<bool>(type: "boolean", nullable: false),
                    DetectedCsvHeaders = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    CsvMappingJson = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    ExtractedTextPreview = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    Notes = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_imported_documents", x => x.Id);
                    table.ForeignKey(
                        name: "FK_imported_documents_import_batches_ImportBatchId",
                        column: x => x.ImportBatchId,
                        principalTable: "import_batches",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "import_records",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    WorkspaceId = table.Column<Guid>(type: "uuid", nullable: false),
                    ImportedDocumentId = table.Column<Guid>(type: "uuid", nullable: false),
                    AccountId = table.Column<Guid>(type: "uuid", nullable: true),
                    CreditCardId = table.Column<Guid>(type: "uuid", nullable: true),
                    ExternalId = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                    TransactionDate = table.Column<DateOnly>(type: "date", nullable: true),
                    PostedDate = table.Column<DateOnly>(type: "date", nullable: true),
                    CompetenceMonth = table.Column<string>(type: "character varying(7)", maxLength: 7, nullable: false),
                    OriginalDescription = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    NormalizedDescription = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    Amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: true),
                    Currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    Kind = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    Direction = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    InstallmentNumber = table.Column<int>(type: "integer", nullable: true),
                    InstallmentTotal = table.Column<int>(type: "integer", nullable: true),
                    SourcePage = table.Column<int>(type: "integer", nullable: true),
                    Status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    Inconsistency = table.Column<string>(type: "character varying(400)", maxLength: 400, nullable: true),
                    Fingerprint = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    IncludeOnConfirm = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_import_records", x => x.Id);
                    table.ForeignKey(
                        name: "FK_import_records_imported_documents_ImportedDocumentId",
                        column: x => x.ImportedDocumentId,
                        principalTable: "imported_documents",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_import_batches_WorkspaceId_CreatedAt",
                table: "import_batches",
                columns: new[] { "WorkspaceId", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_import_records_ImportedDocumentId",
                table: "import_records",
                column: "ImportedDocumentId");

            migrationBuilder.CreateIndex(
                name: "IX_import_records_WorkspaceId_Fingerprint",
                table: "import_records",
                columns: new[] { "WorkspaceId", "Fingerprint" });

            migrationBuilder.CreateIndex(
                name: "IX_imported_documents_ImportBatchId",
                table: "imported_documents",
                column: "ImportBatchId");

            migrationBuilder.CreateIndex(
                name: "IX_imported_documents_WorkspaceId_Sha256",
                table: "imported_documents",
                columns: new[] { "WorkspaceId", "Sha256" });

            migrationBuilder.CreateIndex(
                name: "IX_transactions_ImportBatchId",
                table: "transactions",
                column: "ImportBatchId");

            migrationBuilder.CreateIndex(
                name: "IX_transactions_WorkspaceId_Fingerprint",
                table: "transactions",
                columns: new[] { "WorkspaceId", "Fingerprint" });

            migrationBuilder.CreateIndex(
                name: "IX_transactions_WorkspaceId_TransactionDate",
                table: "transactions",
                columns: new[] { "WorkspaceId", "TransactionDate" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "import_records");

            migrationBuilder.DropTable(
                name: "transactions");

            migrationBuilder.DropTable(
                name: "imported_documents");

            migrationBuilder.DropTable(
                name: "import_batches");
        }
    }
}
