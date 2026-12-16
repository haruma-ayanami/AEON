using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AEON.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class PracticeDeposits : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "practice_deposit",
                schema: "funds",
                columns: table => new
                {
                    deposit_id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    request_id = table.Column<Guid>(type: "uuid", nullable: false),
                    amount = table.Column<decimal>(type: "numeric(38,18)", precision: 38, scale: 18, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    status = table.Column<string>(type: "text", nullable: false),
                    journal_id = table.Column<Guid>(type: "uuid", nullable: true),
                    reviewed_by = table.Column<Guid>(type: "uuid", nullable: true),
                    reviewed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_practice_deposit", x => x.deposit_id);
                    table.CheckConstraint("ck_dev_deposit_actor", "status = 'PENDING' OR (status = 'CANCELLED') = (reviewed_by = user_id)");
                    table.CheckConstraint("ck_dev_deposit_amount", "amount > 0 AND amount <= 10 AND amount = round(amount, 8)");
                    table.CheckConstraint("ck_dev_deposit_status", "status IN ('PENDING','APPROVED','REJECTED','CANCELLED') AND (status = 'APPROVED') = (journal_id IS NOT NULL) AND (status = 'PENDING') = (reviewed_at IS NULL) AND (status = 'PENDING') = (reviewed_by IS NULL)");
                    table.ForeignKey(
                        name: "fk_practice_deposit_app_user_reviewed_by",
                        column: x => x.reviewed_by,
                        principalSchema: "identity",
                        principalTable: "app_user",
                        principalColumn: "user_id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_practice_deposit_app_user_user_id",
                        column: x => x.user_id,
                        principalSchema: "identity",
                        principalTable: "app_user",
                        principalColumn: "user_id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_practice_deposit_ledger_journal_journal_id",
                        column: x => x.journal_id,
                        principalSchema: "funds",
                        principalTable: "ledger_journal",
                        principalColumn: "journal_id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_practice_deposit_journal_id",
                schema: "funds",
                table: "practice_deposit",
                column: "journal_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_practice_deposit_reviewed_by",
                schema: "funds",
                table: "practice_deposit",
                column: "reviewed_by");

            migrationBuilder.CreateIndex(
                name: "ix_practice_deposit_status_created_at",
                schema: "funds",
                table: "practice_deposit",
                columns: new[] { "status", "created_at" });

            migrationBuilder.CreateIndex(
                name: "ix_practice_deposit_user_id",
                schema: "funds",
                table: "practice_deposit",
                column: "user_id",
                unique: true,
                filter: "status = 'PENDING'");

            migrationBuilder.CreateIndex(
                name: "ix_practice_deposit_user_id_request_id",
                schema: "funds",
                table: "practice_deposit",
                columns: new[] { "user_id", "request_id" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "practice_deposit",
                schema: "funds");
        }
    }
}
