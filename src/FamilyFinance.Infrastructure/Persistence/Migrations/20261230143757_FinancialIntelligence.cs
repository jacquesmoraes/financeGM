using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FamilyFinance.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class FinancialIntelligence : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "ManualKind",
                table: "transactions",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "OriginalKind",
                table: "transactions",
                type: "character varying(32)",
                maxLength: 32,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<decimal>(
                name: "Amount",
                table: "transaction_reconciliations",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<string>(
                name: "LeftPreviousKind",
                table: "transaction_reconciliations",
                type: "character varying(32)",
                maxLength: 32,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "RightPreviousKind",
                table: "transaction_reconciliations",
                type: "character varying(32)",
                maxLength: 32,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "AccountId",
                table: "merchants",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "CreditCardId",
                table: "merchants",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "InstitutionId",
                table: "merchants",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Origin",
                table: "merchants",
                type: "character varying(16)",
                maxLength: 16,
                nullable: false,
                defaultValue: "Manual");

            migrationBuilder.AddColumn<Guid>(
                name: "SourceRuleId",
                table: "merchants",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "OriginalKind",
                table: "import_records",
                type: "character varying(32)",
                maxLength: 32,
                nullable: false,
                defaultValue: "");

            migrationBuilder.Sql("""
                UPDATE transactions SET "OriginalKind" = "Kind" WHERE "OriginalKind" = '';
                UPDATE import_records SET "OriginalKind" = "Kind" WHERE "OriginalKind" = '';
                UPDATE merchants SET "Origin" = 'Manual' WHERE "Origin" = '';
                UPDATE transaction_reconciliations AS reconciliation
                SET "Amount" = LEAST(left_tx."Amount", right_tx."Amount")
                FROM transactions AS left_tx, transactions AS right_tx
                WHERE reconciliation."LeftTransactionId" = left_tx."Id"
                  AND reconciliation."RightTransactionId" = right_tx."Id"
                  AND reconciliation."Amount" = 0;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ManualKind",
                table: "transactions");

            migrationBuilder.DropColumn(
                name: "OriginalKind",
                table: "transactions");

            migrationBuilder.DropColumn(
                name: "Amount",
                table: "transaction_reconciliations");

            migrationBuilder.DropColumn(
                name: "LeftPreviousKind",
                table: "transaction_reconciliations");

            migrationBuilder.DropColumn(
                name: "RightPreviousKind",
                table: "transaction_reconciliations");

            migrationBuilder.DropColumn(
                name: "AccountId",
                table: "merchants");

            migrationBuilder.DropColumn(
                name: "CreditCardId",
                table: "merchants");

            migrationBuilder.DropColumn(
                name: "InstitutionId",
                table: "merchants");

            migrationBuilder.DropColumn(
                name: "Origin",
                table: "merchants");

            migrationBuilder.DropColumn(
                name: "SourceRuleId",
                table: "merchants");

            migrationBuilder.DropColumn(
                name: "OriginalKind",
                table: "import_records");
        }
    }
}
