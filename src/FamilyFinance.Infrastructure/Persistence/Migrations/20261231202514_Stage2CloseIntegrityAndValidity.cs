using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FamilyFinance.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Stage2CloseIntegrityAndValidity : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "ImportedDocumentId",
                table: "monthly_coverage_confirmations",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "CompletenessEvidenceDocumentId",
                table: "investment_position_snapshots",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "CompletenessValidatedByUserId",
                table: "investment_position_snapshots",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CompletenessValidationEvidence",
                table: "investment_position_snapshots",
                type: "character varying(400)",
                maxLength: 400,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CompletenessValidationReason",
                table: "investment_position_snapshots",
                type: "character varying(400)",
                maxLength: 400,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "DuplicateReviewDecision",
                table: "import_records",
                type: "character varying(32)",
                maxLength: 32,
                nullable: false,
                defaultValue: "None");

            migrationBuilder.AddColumn<string>(
                name: "OmitReason",
                table: "import_records",
                type: "character varying(400)",
                maxLength: 400,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ValidFromMonth",
                table: "credit_cards",
                type: "character varying(7)",
                maxLength: 7,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ValidToMonth",
                table: "credit_cards",
                type: "character varying(7)",
                maxLength: 7,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ValidFromMonth",
                table: "accounts",
                type: "character varying(7)",
                maxLength: 7,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ValidToMonth",
                table: "accounts",
                type: "character varying(7)",
                maxLength: 7,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_monthly_coverage_confirmations_ImportedDocumentId",
                table: "monthly_coverage_confirmations",
                column: "ImportedDocumentId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_monthly_coverage_confirmations_ImportedDocumentId",
                table: "monthly_coverage_confirmations");

            migrationBuilder.DropColumn(
                name: "ImportedDocumentId",
                table: "monthly_coverage_confirmations");

            migrationBuilder.DropColumn(
                name: "CompletenessEvidenceDocumentId",
                table: "investment_position_snapshots");

            migrationBuilder.DropColumn(
                name: "CompletenessValidatedByUserId",
                table: "investment_position_snapshots");

            migrationBuilder.DropColumn(
                name: "CompletenessValidationEvidence",
                table: "investment_position_snapshots");

            migrationBuilder.DropColumn(
                name: "CompletenessValidationReason",
                table: "investment_position_snapshots");

            migrationBuilder.DropColumn(
                name: "DuplicateReviewDecision",
                table: "import_records");

            migrationBuilder.DropColumn(
                name: "OmitReason",
                table: "import_records");

            migrationBuilder.DropColumn(
                name: "ValidFromMonth",
                table: "credit_cards");

            migrationBuilder.DropColumn(
                name: "ValidToMonth",
                table: "credit_cards");

            migrationBuilder.DropColumn(
                name: "ValidFromMonth",
                table: "accounts");

            migrationBuilder.DropColumn(
                name: "ValidToMonth",
                table: "accounts");
        }
    }
}
