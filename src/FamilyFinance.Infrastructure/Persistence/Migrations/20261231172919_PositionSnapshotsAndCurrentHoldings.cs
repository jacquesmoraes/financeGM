using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FamilyFinance.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class PositionSnapshotsAndCurrentHoldings : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "SnapshotId",
                table: "investment_positions",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "investment_position_snapshots",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    WorkspaceId = table.Column<Guid>(type: "uuid", nullable: false),
                    AccountId = table.Column<Guid>(type: "uuid", nullable: false),
                    ReferenceDate = table.Column<DateOnly>(type: "date", nullable: false),
                    ImportedDocumentId = table.Column<Guid>(type: "uuid", nullable: true),
                    ImportBatchId = table.Column<Guid>(type: "uuid", nullable: true),
                    IsCurrent = table.Column<bool>(type: "boolean", nullable: false, defaultValue: true),
                    ReplacedSnapshotId = table.Column<Guid>(type: "uuid", nullable: true),
                    ReplacedBySnapshotId = table.Column<Guid>(type: "uuid", nullable: true),
                    IsReversed = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
                    Completeness = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    CompletenessValidatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_investment_position_snapshots", x => x.Id);
                    table.ForeignKey(
                        name: "FK_investment_position_snapshots_accounts_AccountId",
                        column: x => x.AccountId,
                        principalTable: "accounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_investment_position_snapshots_workspaces_WorkspaceId",
                        column: x => x.WorkspaceId,
                        principalTable: "workspaces",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_investment_positions_SnapshotId",
                table: "investment_positions",
                column: "SnapshotId");

            migrationBuilder.CreateIndex(
                name: "IX_investment_position_snapshots_AccountId",
                table: "investment_position_snapshots",
                column: "AccountId");

            migrationBuilder.CreateIndex(
                name: "IX_investment_position_snapshots_ImportBatchId",
                table: "investment_position_snapshots",
                column: "ImportBatchId");

            migrationBuilder.CreateIndex(
                name: "IX_investment_position_snapshots_WorkspaceId_AccountId_Refere~1",
                table: "investment_position_snapshots",
                columns: new[] { "WorkspaceId", "AccountId", "ReferenceDate", "IsCurrent" });

            migrationBuilder.AddForeignKey(
                name: "FK_investment_positions_investment_position_snapshots_Snapshot~",
                table: "investment_positions",
                column: "SnapshotId",
                principalTable: "investment_position_snapshots",
                principalColumn: "Id");

            migrationBuilder.Sql("""
                INSERT INTO investment_position_snapshots (
                    "Id",
                    "WorkspaceId",
                    "AccountId",
                    "ReferenceDate",
                    "ImportedDocumentId",
                    "ImportBatchId",
                    "IsCurrent",
                    "ReplacedSnapshotId",
                    "ReplacedBySnapshotId",
                    "IsReversed",
                    "Completeness",
                    "CompletenessValidatedAt",
                    "CreatedAt",
                    "UpdatedAt")
                SELECT
                    gen_random_uuid(),
                    grouped."WorkspaceId",
                    grouped."AccountId",
                    grouped."ReferenceDate",
                    grouped."ImportedDocumentId",
                    grouped."ImportBatchId",
                    NOT grouped."AllReversed",
                    NULL,
                    NULL,
                    grouped."AllReversed",
                    CASE
                        WHEN document."Notes" ILIKE '%ainda não possui layout observado%' THEN 'IncompleteUnrecognizedSection'
                        ELSE 'Complete'
                    END,
                    NULL,
                    grouped."CreatedAt",
                    grouped."UpdatedAt"
                FROM (
                    SELECT
                        "WorkspaceId",
                        "AccountId",
                        "ReferenceDate",
                        "ImportedDocumentId",
                        "ImportBatchId",
                        BOOL_AND("IsReversed") AS "AllReversed",
                        MIN("CreatedAt") AS "CreatedAt",
                        MAX("UpdatedAt") AS "UpdatedAt"
                    FROM investment_positions
                    GROUP BY "WorkspaceId", "AccountId", "ReferenceDate", "ImportedDocumentId", "ImportBatchId"
                ) AS grouped
                LEFT JOIN imported_documents AS document
                    ON document."Id" = grouped."ImportedDocumentId";

                UPDATE investment_positions AS position
                SET "SnapshotId" = snapshot."Id"
                FROM investment_position_snapshots AS snapshot
                WHERE position."WorkspaceId" = snapshot."WorkspaceId"
                  AND position."AccountId" = snapshot."AccountId"
                  AND position."ReferenceDate" = snapshot."ReferenceDate"
                  AND position."ImportedDocumentId" IS NOT DISTINCT FROM snapshot."ImportedDocumentId"
                  AND position."ImportBatchId" IS NOT DISTINCT FROM snapshot."ImportBatchId";

                WITH ranked AS (
                    SELECT
                        "Id",
                        ROW_NUMBER() OVER (
                            PARTITION BY "WorkspaceId", "AccountId", "ReferenceDate"
                            ORDER BY "CreatedAt" DESC, "Id" DESC) AS rank
                    FROM investment_position_snapshots
                    WHERE "IsCurrent" = TRUE
                      AND "IsReversed" = FALSE
                )
                UPDATE investment_position_snapshots AS snapshot
                SET "IsCurrent" = FALSE,
                    "UpdatedAt" = NOW()
                FROM ranked
                WHERE snapshot."Id" = ranked."Id"
                  AND ranked.rank > 1;

                UPDATE investment_position_snapshots AS older
                SET "ReplacedBySnapshotId" = newer."Id"
                FROM investment_position_snapshots AS newer
                WHERE older."WorkspaceId" = newer."WorkspaceId"
                  AND older."AccountId" = newer."AccountId"
                  AND older."ReferenceDate" = newer."ReferenceDate"
                  AND older."IsReversed" = FALSE
                  AND older."IsCurrent" = FALSE
                  AND newer."IsCurrent" = TRUE
                  AND newer."IsReversed" = FALSE
                  AND older."ReplacedBySnapshotId" IS NULL;

                UPDATE investment_position_snapshots AS newer
                SET "ReplacedSnapshotId" = older."Id"
                FROM investment_position_snapshots AS older
                WHERE older."ReplacedBySnapshotId" = newer."Id"
                  AND newer."ReplacedSnapshotId" IS NULL;
                """);

            migrationBuilder.CreateIndex(
                name: "IX_investment_position_snapshots_WorkspaceId_AccountId_Referen~",
                table: "investment_position_snapshots",
                columns: new[] { "WorkspaceId", "AccountId", "ReferenceDate" },
                unique: true,
                filter: "\"IsCurrent\" = TRUE AND \"IsReversed\" = FALSE");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_investment_positions_investment_position_snapshots_Snapshot~",
                table: "investment_positions");

            migrationBuilder.DropTable(
                name: "investment_position_snapshots");

            migrationBuilder.DropIndex(
                name: "IX_investment_positions_SnapshotId",
                table: "investment_positions");

            migrationBuilder.DropColumn(
                name: "SnapshotId",
                table: "investment_positions");
        }
    }
}
