using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FamilyFinance.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class DocumentDeclaredBalances : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "AvailableBalance",
                table: "imported_documents",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "BalanceDivergence",
                table: "imported_documents",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "BalanceValidationStatus",
                table: "imported_documents",
                type: "character varying(32)",
                maxLength: 32,
                nullable: false,
                defaultValue: "NotProvided");

            migrationBuilder.AddColumn<decimal>(
                name: "ClosingBalance",
                table: "imported_documents",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "ClosingBalanceDate",
                table: "imported_documents",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "ExpectedClosingBalance",
                table: "imported_documents",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "MovementNet",
                table: "imported_documents",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "OpeningBalance",
                table: "imported_documents",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "AvailableBalance",
                table: "imported_documents");

            migrationBuilder.DropColumn(
                name: "BalanceDivergence",
                table: "imported_documents");

            migrationBuilder.DropColumn(
                name: "BalanceValidationStatus",
                table: "imported_documents");

            migrationBuilder.DropColumn(
                name: "ClosingBalance",
                table: "imported_documents");

            migrationBuilder.DropColumn(
                name: "ClosingBalanceDate",
                table: "imported_documents");

            migrationBuilder.DropColumn(
                name: "ExpectedClosingBalance",
                table: "imported_documents");

            migrationBuilder.DropColumn(
                name: "MovementNet",
                table: "imported_documents");

            migrationBuilder.DropColumn(
                name: "OpeningBalance",
                table: "imported_documents");
        }
    }
}
