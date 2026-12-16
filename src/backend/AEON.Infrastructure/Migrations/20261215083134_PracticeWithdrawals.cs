using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AEON.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class PracticeWithdrawals : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "withdrawal_whitelist",
                schema: "funds",
                columns: table => new
                {
                    whitelist_id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    network_id = table.Column<short>(type: "smallint", nullable: false),
                    address = table.Column<string>(type: "text", nullable: false),
                    label = table.Column<string>(type: "text", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    removed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_withdrawal_whitelist", x => x.whitelist_id);
                    table.UniqueConstraint("ak_withdrawal_whitelist_whitelist_id_user_id", x => new { x.whitelist_id, x.user_id });
                    table.ForeignKey(
                        name: "fk_withdrawal_whitelist_app_user_user_id",
                        column: x => x.user_id,
                        principalSchema: "identity",
                        principalTable: "app_user",
                        principalColumn: "user_id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_withdrawal_whitelist_blockchain_network_network_id",
                        column: x => x.network_id,
                        principalSchema: "catalog",
                        principalTable: "blockchain_network",
                        principalColumn: "network_id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "withdrawal",
                schema: "funds",
                columns: table => new
                {
                    withdrawal_id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    whitelist_id = table.Column<Guid>(type: "uuid", nullable: false),
                    request_id = table.Column<Guid>(type: "uuid", nullable: false),
                    asset_id = table.Column<int>(type: "integer", nullable: false),
                    address = table.Column<string>(type: "text", nullable: false),
                    label = table.Column<string>(type: "text", nullable: false),
                    amount = table.Column<decimal>(type: "numeric(38,18)", precision: 38, scale: 18, nullable: false),
                    hold_journal_id = table.Column<Guid>(type: "uuid", nullable: false),
                    settle_journal_id = table.Column<Guid>(type: "uuid", nullable: true),
                    status = table.Column<string>(type: "text", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    mfa_verified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    reviewed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    reviewed_by = table.Column<Guid>(type: "uuid", nullable: true),
                    reason = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_withdrawal", x => x.withdrawal_id);
                    table.CheckConstraint("ck_withdrawal_amount", "amount > 0");
                    table.CheckConstraint("ck_withdrawal_approver", "status <> 'APPROVED' OR (reviewed_by IS NOT NULL AND reviewed_by <> user_id)");
                    table.CheckConstraint("ck_withdrawal_state", "status IN ('PENDING','APPROVED','REJECTED','CANCELLED') AND (status = 'PENDING') = (settle_journal_id IS NULL) AND (status = 'PENDING') = (reviewed_at IS NULL)");
                    table.ForeignKey(
                        name: "fk_withdrawal_app_user_reviewed_by",
                        column: x => x.reviewed_by,
                        principalSchema: "identity",
                        principalTable: "app_user",
                        principalColumn: "user_id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_withdrawal_app_user_user_id",
                        column: x => x.user_id,
                        principalSchema: "identity",
                        principalTable: "app_user",
                        principalColumn: "user_id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_withdrawal_asset_asset_id",
                        column: x => x.asset_id,
                        principalSchema: "catalog",
                        principalTable: "asset",
                        principalColumn: "asset_id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_withdrawal_ledger_journal_hold_journal_id",
                        column: x => x.hold_journal_id,
                        principalSchema: "funds",
                        principalTable: "ledger_journal",
                        principalColumn: "journal_id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_withdrawal_ledger_journal_settle_journal_id",
                        column: x => x.settle_journal_id,
                        principalSchema: "funds",
                        principalTable: "ledger_journal",
                        principalColumn: "journal_id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_withdrawal_withdrawal_whitelist_whitelist_id_user_id",
                        columns: x => new { x.whitelist_id, x.user_id },
                        principalSchema: "funds",
                        principalTable: "withdrawal_whitelist",
                        principalColumns: new[] { "whitelist_id", "user_id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_withdrawal_asset_id",
                schema: "funds",
                table: "withdrawal",
                column: "asset_id");

            migrationBuilder.CreateIndex(
                name: "ix_withdrawal_hold_journal_id",
                schema: "funds",
                table: "withdrawal",
                column: "hold_journal_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_withdrawal_reviewed_by",
                schema: "funds",
                table: "withdrawal",
                column: "reviewed_by");

            migrationBuilder.CreateIndex(
                name: "ix_withdrawal_settle_journal_id",
                schema: "funds",
                table: "withdrawal",
                column: "settle_journal_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_withdrawal_status_created_at",
                schema: "funds",
                table: "withdrawal",
                columns: new[] { "status", "created_at" });

            migrationBuilder.CreateIndex(
                name: "ix_withdrawal_user_id_request_id",
                schema: "funds",
                table: "withdrawal",
                columns: new[] { "user_id", "request_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_withdrawal_whitelist_id_user_id",
                schema: "funds",
                table: "withdrawal",
                columns: new[] { "whitelist_id", "user_id" });

            migrationBuilder.CreateIndex(
                name: "ix_withdrawal_whitelist_network_id",
                schema: "funds",
                table: "withdrawal_whitelist",
                column: "network_id");

            migrationBuilder.CreateIndex(
                name: "ix_withdrawal_whitelist_user_id_network_id_address",
                schema: "funds",
                table: "withdrawal_whitelist",
                columns: new[] { "user_id", "network_id", "address" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "withdrawal",
                schema: "funds");

            migrationBuilder.DropTable(
                name: "withdrawal_whitelist",
                schema: "funds");
        }
    }
}
