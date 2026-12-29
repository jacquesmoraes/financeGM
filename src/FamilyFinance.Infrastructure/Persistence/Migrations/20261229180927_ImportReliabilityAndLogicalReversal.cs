using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FamilyFinance.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ImportReliabilityAndLogicalReversal : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "IsReversed",
                table: "transactions",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "ReversedAt",
                table: "transactions",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_transactions_WorkspaceId_IsReversed",
                table: "transactions",
                columns: new[] { "WorkspaceId", "IsReversed" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_transactions_WorkspaceId_IsReversed",
                table: "transactions");

            migrationBuilder.DropColumn(
                name: "IsReversed",
                table: "transactions");

            migrationBuilder.DropColumn(
                name: "ReversedAt",
                table: "transactions");
        }
    }
}
