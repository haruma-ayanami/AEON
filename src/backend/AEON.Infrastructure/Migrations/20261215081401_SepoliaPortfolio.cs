using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AEON.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class SepoliaPortfolio : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddUniqueConstraint(
                name: "ak_wallet_wallet_id_network_id",
                schema: "chain",
                table: "wallet",
                columns: new[] { "wallet_id", "network_id" });

            migrationBuilder.CreateTable(
                name: "chain_transaction",
                schema: "chain",
                columns: table => new
                {
                    tx_id = table.Column<Guid>(type: "uuid", nullable: false),
                    network_id = table.Column<short>(type: "smallint", nullable: false),
                    tx_hash = table.Column<string>(type: "character varying(66)", maxLength: 66, nullable: false),
                    status = table.Column<string>(type: "text", nullable: false),
                    origin = table.Column<string>(type: "text", nullable: false),
                    block_number = table.Column<long>(type: "bigint", nullable: false),
                    block_hash = table.Column<string>(type: "text", nullable: false),
                    block_time = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_chain_transaction", x => x.tx_id);
                    table.ForeignKey(
                        name: "fk_chain_transaction_blockchain_network_network_id",
                        column: x => x.network_id,
                        principalSchema: "catalog",
                        principalTable: "blockchain_network",
                        principalColumn: "network_id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "wallet_address",
                schema: "chain",
                columns: table => new
                {
                    address_id = table.Column<Guid>(type: "uuid", nullable: false),
                    wallet_id = table.Column<Guid>(type: "uuid", nullable: false),
                    network_id = table.Column<short>(type: "smallint", nullable: false),
                    address = table.Column<string>(type: "character varying(42)", maxLength: 42, nullable: false),
                    address_type = table.Column<string>(type: "text", nullable: false),
                    status = table.Column<string>(type: "text", nullable: false),
                    ownership_verified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_wallet_address", x => x.address_id);
                    table.ForeignKey(
                        name: "fk_wallet_address_wallet_wallet_id_network_id",
                        columns: x => new { x.wallet_id, x.network_id },
                        principalSchema: "chain",
                        principalTable: "wallet",
                        principalColumns: new[] { "wallet_id", "network_id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "chain_transfer",
                schema: "chain",
                columns: table => new
                {
                    transfer_id = table.Column<Guid>(type: "uuid", nullable: false),
                    tx_id = table.Column<Guid>(type: "uuid", nullable: false),
                    asset_id = table.Column<int>(type: "integer", nullable: false),
                    position = table.Column<int>(type: "integer", nullable: false),
                    from_address = table.Column<string>(type: "text", nullable: false),
                    to_address = table.Column<string>(type: "text", nullable: false),
                    amount = table.Column<decimal>(type: "numeric(38,18)", precision: 38, scale: 18, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_chain_transfer", x => x.transfer_id);
                    table.CheckConstraint("ck_positive_transfer", "amount > 0");
                    table.ForeignKey(
                        name: "fk_chain_transfer_asset_asset_id",
                        column: x => x.asset_id,
                        principalSchema: "catalog",
                        principalTable: "asset",
                        principalColumn: "asset_id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_chain_transfer_chain_transaction_tx_id",
                        column: x => x.tx_id,
                        principalSchema: "chain",
                        principalTable: "chain_transaction",
                        principalColumn: "tx_id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "address_balance",
                schema: "chain",
                columns: table => new
                {
                    address_id = table.Column<Guid>(type: "uuid", nullable: false),
                    asset_id = table.Column<int>(type: "integer", nullable: false),
                    balance = table.Column<decimal>(type: "numeric(38,18)", precision: 38, scale: 18, nullable: false),
                    first_block = table.Column<long>(type: "bigint", nullable: false),
                    block_number = table.Column<long>(type: "bigint", nullable: false),
                    block_hash = table.Column<string>(type: "text", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_address_balance", x => new { x.address_id, x.asset_id });
                    table.CheckConstraint("ck_balance_state", "balance >= 0 AND first_block <= block_number");
                    table.ForeignKey(
                        name: "fk_address_balance_asset_asset_id",
                        column: x => x.asset_id,
                        principalSchema: "catalog",
                        principalTable: "asset",
                        principalColumn: "asset_id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_address_balance_wallet_address_address_id",
                        column: x => x.address_id,
                        principalSchema: "chain",
                        principalTable: "wallet_address",
                        principalColumn: "address_id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_address_balance_asset_id",
                schema: "chain",
                table: "address_balance",
                column: "asset_id");

            migrationBuilder.CreateIndex(
                name: "ix_chain_transaction_network_id_block_number",
                schema: "chain",
                table: "chain_transaction",
                columns: new[] { "network_id", "block_number" });

            migrationBuilder.CreateIndex(
                name: "ix_chain_transaction_network_id_tx_hash",
                schema: "chain",
                table: "chain_transaction",
                columns: new[] { "network_id", "tx_hash" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_chain_transfer_asset_id",
                schema: "chain",
                table: "chain_transfer",
                column: "asset_id");

            migrationBuilder.CreateIndex(
                name: "ix_chain_transfer_from_address",
                schema: "chain",
                table: "chain_transfer",
                column: "from_address");

            migrationBuilder.CreateIndex(
                name: "ix_chain_transfer_to_address",
                schema: "chain",
                table: "chain_transfer",
                column: "to_address");

            migrationBuilder.CreateIndex(
                name: "ix_chain_transfer_tx_id_position",
                schema: "chain",
                table: "chain_transfer",
                columns: new[] { "tx_id", "position" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_wallet_address_network_id_address",
                schema: "chain",
                table: "wallet_address",
                columns: new[] { "network_id", "address" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_wallet_address_wallet_id_network_id",
                schema: "chain",
                table: "wallet_address",
                columns: new[] { "wallet_id", "network_id" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "address_balance",
                schema: "chain");

            migrationBuilder.DropTable(
                name: "chain_transfer",
                schema: "chain");

            migrationBuilder.DropTable(
                name: "wallet_address",
                schema: "chain");

            migrationBuilder.DropTable(
                name: "chain_transaction",
                schema: "chain");

            migrationBuilder.DropUniqueConstraint(
                name: "ak_wallet_wallet_id_network_id",
                schema: "chain",
                table: "wallet");
        }
    }
}
