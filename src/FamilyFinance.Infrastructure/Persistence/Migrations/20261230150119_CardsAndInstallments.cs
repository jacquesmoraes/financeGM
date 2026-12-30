using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FamilyFinance.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class CardsAndInstallments : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "SettledInvoiceId",
                table: "transactions",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "FirstCompetenceMonth",
                table: "installment_plans",
                type: "character varying(7)",
                maxLength: 7,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<bool>(
                name: "NeedsReview",
                table: "installment_plans",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AlterColumn<string>(
                name: "Status",
                table: "credit_card_invoices",
                type: "character varying(32)",
                maxLength: 32,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(16)",
                oldMaxLength: 16);

            migrationBuilder.AddColumn<decimal>(
                name: "DeclaredTotal",
                table: "credit_card_invoices",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "PreviousBalance",
                table: "credit_card_invoices",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "SourceDocumentId",
                table: "credit_card_invoices",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_transactions_SettledInvoiceId",
                table: "transactions",
                column: "SettledInvoiceId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_transactions_SettledInvoiceId",
                table: "transactions");

            migrationBuilder.DropColumn(
                name: "SettledInvoiceId",
                table: "transactions");

            migrationBuilder.DropColumn(
                name: "FirstCompetenceMonth",
                table: "installment_plans");

            migrationBuilder.DropColumn(
                name: "NeedsReview",
                table: "installment_plans");

            migrationBuilder.DropColumn(
                name: "DeclaredTotal",
                table: "credit_card_invoices");

            migrationBuilder.DropColumn(
                name: "PreviousBalance",
                table: "credit_card_invoices");

            migrationBuilder.DropColumn(
                name: "SourceDocumentId",
                table: "credit_card_invoices");

            migrationBuilder.AlterColumn<string>(
                name: "Status",
                table: "credit_card_invoices",
                type: "character varying(16)",
                maxLength: 16,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(32)",
                oldMaxLength: 32);
        }
    }
}
