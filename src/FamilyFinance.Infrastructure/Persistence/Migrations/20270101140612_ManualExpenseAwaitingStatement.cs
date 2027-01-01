using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FamilyFinance.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ManualExpenseAwaitingStatement : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "AwaitingStatement",
                table: "transactions",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "IsManual",
                table: "transactions",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "UserNote",
                table: "transactions",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ManualMatchDecision",
                table: "import_records",
                type: "character varying(32)",
                maxLength: 32,
                nullable: false,
                defaultValue: "None");

            migrationBuilder.AddColumn<Guid>(
                name: "MatchedManualTransactionId",
                table: "import_records",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_import_records_MatchedManualTransactionId",
                table: "import_records",
                column: "MatchedManualTransactionId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_import_records_MatchedManualTransactionId",
                table: "import_records");

            migrationBuilder.DropColumn(
                name: "AwaitingStatement",
                table: "transactions");

            migrationBuilder.DropColumn(
                name: "IsManual",
                table: "transactions");

            migrationBuilder.DropColumn(
                name: "UserNote",
                table: "transactions");

            migrationBuilder.DropColumn(
                name: "ManualMatchDecision",
                table: "import_records");

            migrationBuilder.DropColumn(
                name: "MatchedManualTransactionId",
                table: "import_records");
        }
    }
}
