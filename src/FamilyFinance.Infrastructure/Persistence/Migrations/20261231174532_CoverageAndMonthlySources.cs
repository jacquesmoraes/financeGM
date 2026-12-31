using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FamilyFinance.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class CoverageAndMonthlySources : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateOnly>(
                name: "CoverageEndDate",
                table: "imported_documents",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "CoverageStartDate",
                table: "imported_documents",
                type: "date",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "monthly_coverage_confirmations",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    WorkspaceId = table.Column<Guid>(type: "uuid", nullable: false),
                    CompetenceMonth = table.Column<string>(type: "character varying(7)", maxLength: 7, nullable: false),
                    SourceKey = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    AccountId = table.Column<Guid>(type: "uuid", nullable: true),
                    CreditCardId = table.Column<Guid>(type: "uuid", nullable: true),
                    DocumentType = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    Kind = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    Reason = table.Column<string>(type: "character varying(400)", maxLength: 400, nullable: false),
                    ConfirmedByUserId = table.Column<Guid>(type: "uuid", nullable: false),
                    ConfirmedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_monthly_coverage_confirmations", x => x.Id);
                    table.ForeignKey(
                        name: "FK_monthly_coverage_confirmations_workspaces_WorkspaceId",
                        column: x => x.WorkspaceId,
                        principalTable: "workspaces",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "monthly_expected_sources",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    WorkspaceId = table.Column<Guid>(type: "uuid", nullable: false),
                    CompetenceMonth = table.Column<string>(type: "character varying(7)", maxLength: 7, nullable: false),
                    SourceKey = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    InstitutionId = table.Column<Guid>(type: "uuid", nullable: false),
                    AccountId = table.Column<Guid>(type: "uuid", nullable: true),
                    CreditCardId = table.Column<Guid>(type: "uuid", nullable: true),
                    TargetName = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    DocumentType = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_monthly_expected_sources", x => x.Id);
                    table.ForeignKey(
                        name: "FK_monthly_expected_sources_workspaces_WorkspaceId",
                        column: x => x.WorkspaceId,
                        principalTable: "workspaces",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_monthly_coverage_confirmations_WorkspaceId_CompetenceMonth_~",
                table: "monthly_coverage_confirmations",
                columns: new[] { "WorkspaceId", "CompetenceMonth", "SourceKey" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_monthly_expected_sources_WorkspaceId_CompetenceMonth_Source~",
                table: "monthly_expected_sources",
                columns: new[] { "WorkspaceId", "CompetenceMonth", "SourceKey" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "monthly_coverage_confirmations");

            migrationBuilder.DropTable(
                name: "monthly_expected_sources");

            migrationBuilder.DropColumn(
                name: "CoverageEndDate",
                table: "imported_documents");

            migrationBuilder.DropColumn(
                name: "CoverageStartDate",
                table: "imported_documents");
        }
    }
}
