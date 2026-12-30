using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FamilyFinance.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ExternalContributionsAndPaymentAllocations : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "LeftPreviousReviewStatus",
                table: "transaction_reconciliations",
                type: "character varying(32)",
                maxLength: 32,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "RightPreviousReviewStatus",
                table: "transaction_reconciliations",
                type: "character varying(32)",
                maxLength: 32,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "invoice_payment_allocations",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    WorkspaceId = table.Column<Guid>(type: "uuid", nullable: false),
                    TransactionId = table.Column<Guid>(type: "uuid", nullable: false),
                    InvoiceId = table.Column<Guid>(type: "uuid", nullable: false),
                    Amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_invoice_payment_allocations", x => x.Id);
                    table.ForeignKey(
                        name: "FK_invoice_payment_allocations_credit_card_invoices_InvoiceId",
                        column: x => x.InvoiceId,
                        principalTable: "credit_card_invoices",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_invoice_payment_allocations_transactions_TransactionId",
                        column: x => x.TransactionId,
                        principalTable: "transactions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_invoice_payment_allocations_workspaces_WorkspaceId",
                        column: x => x.WorkspaceId,
                        principalTable: "workspaces",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_invoice_payment_allocations_InvoiceId",
                table: "invoice_payment_allocations",
                column: "InvoiceId");

            migrationBuilder.CreateIndex(
                name: "IX_invoice_payment_allocations_TransactionId_InvoiceId",
                table: "invoice_payment_allocations",
                columns: new[] { "TransactionId", "InvoiceId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_invoice_payment_allocations_WorkspaceId",
                table: "invoice_payment_allocations",
                column: "WorkspaceId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "invoice_payment_allocations");

            migrationBuilder.DropColumn(
                name: "LeftPreviousReviewStatus",
                table: "transaction_reconciliations");

            migrationBuilder.DropColumn(
                name: "RightPreviousReviewStatus",
                table: "transaction_reconciliations");
        }
    }
}
