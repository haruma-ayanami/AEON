using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace AEON.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class NativeChainsAndPasskeys : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "native_watch_address",
                schema: "chain",
                columns: table => new
                {
                    address_id = table.Column<Guid>(type: "uuid", nullable: false),
                    wallet_id = table.Column<Guid>(type: "uuid", nullable: false),
                    network_id = table.Column<short>(type: "smallint", nullable: false),
                    address = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    label = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    confirmed_units = table.Column<decimal>(type: "numeric(38,0)", precision: 38, scale: 0, nullable: false),
                    pending_units = table.Column<decimal>(type: "numeric(38,0)", precision: 38, scale: 0, nullable: false),
                    block_number = table.Column<long>(type: "bigint", nullable: true),
                    error = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_native_watch_address", x => x.address_id);
                    table.ForeignKey(
                        name: "fk_native_watch_address_wallet_wallet_id_network_id",
                        columns: x => new { x.wallet_id, x.network_id },
                        principalSchema: "chain",
                        principalTable: "wallet",
                        principalColumns: new[] { "wallet_id", "network_id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "passkey",
                schema: "identity",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    credential_id = table.Column<byte[]>(type: "bytea", nullable: false),
                    public_key = table.Column<byte[]>(type: "bytea", nullable: false),
                    label = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    sign_count = table.Column<long>(type: "bigint", nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    last_used_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_passkey", x => x.id);
                    table.ForeignKey(
                        name: "fk_passkey_app_user_user_id",
                        column: x => x.user_id,
                        principalSchema: "identity",
                        principalTable: "app_user",
                        principalColumn: "user_id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "passkey_challenge",
                schema: "identity",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    kind = table.Column<string>(type: "text", nullable: false),
                    options = table.Column<string>(type: "text", nullable: false),
                    origin = table.Column<string>(type: "text", nullable: false),
                    security_stamp = table.Column<Guid>(type: "uuid", nullable: true),
                    label = table.Column<string>(type: "text", nullable: true),
                    expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    used_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_passkey_challenge", x => x.id);
                    table.ForeignKey(
                        name: "fk_passkey_challenge_app_user_user_id",
                        column: x => x.user_id,
                        principalSchema: "identity",
                        principalTable: "app_user",
                        principalColumn: "user_id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "native_transfer",
                schema: "chain",
                columns: table => new
                {
                    transfer_id = table.Column<Guid>(type: "uuid", nullable: false),
                    address_id = table.Column<Guid>(type: "uuid", nullable: false),
                    tx_hash = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    delta_units = table.Column<decimal>(type: "numeric(38,0)", precision: 38, scale: 0, nullable: false),
                    status = table.Column<string>(type: "text", nullable: false),
                    block_time = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    block_number = table.Column<long>(type: "bigint", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_native_transfer", x => x.transfer_id);
                    table.ForeignKey(
                        name: "fk_native_transfer_native_watch_address_address_id",
                        column: x => x.address_id,
                        principalSchema: "chain",
                        principalTable: "native_watch_address",
                        principalColumn: "address_id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.InsertData(
                schema: "catalog",
                table: "blockchain_network",
                columns: new[] { "network_id", "chain_id", "code", "explorer_tx_url", "family", "is_active", "is_testnet", "name" },
                values: new object[,]
                {
                    { (short)4, null, "SOL_DEVNET", "https://explorer.solana.com/tx/{hash}?cluster=devnet", "SOLANA", true, true, "Solana Devnet" },
                    { (short)5, null, "BTC_TESTNET", "https://blockstream.info/testnet/tx/{hash}", "BITCOIN", true, true, "Bitcoin Testnet" }
                });

            migrationBuilder.InsertData(
                schema: "catalog",
                table: "asset",
                columns: new[] { "asset_id", "asset_type", "contract_address", "decimals", "is_active", "name", "network_id", "symbol" },
                values: new object[,]
                {
                    { 10001, "NATIVE", null, (short)9, true, "Solana", (short)4, "SOL" },
                    { 10002, "NATIVE", null, (short)8, true, "Bitcoin", (short)5, "BTC" }
                });

            migrationBuilder.CreateIndex(
                name: "ix_native_transfer_address_id_tx_hash",
                schema: "chain",
                table: "native_transfer",
                columns: new[] { "address_id", "tx_hash" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_native_watch_address_updated_at",
                schema: "chain",
                table: "native_watch_address",
                column: "updated_at");

            migrationBuilder.CreateIndex(
                name: "ix_native_watch_address_wallet_id_address",
                schema: "chain",
                table: "native_watch_address",
                columns: new[] { "wallet_id", "address" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_native_watch_address_wallet_id_network_id",
                schema: "chain",
                table: "native_watch_address",
                columns: new[] { "wallet_id", "network_id" });

            migrationBuilder.CreateIndex(
                name: "ix_passkey_credential_id",
                schema: "identity",
                table: "passkey",
                column: "credential_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_passkey_user_id",
                schema: "identity",
                table: "passkey",
                column: "user_id");

            migrationBuilder.CreateIndex(
                name: "ix_passkey_challenge_expires_at",
                schema: "identity",
                table: "passkey_challenge",
                column: "expires_at");

            migrationBuilder.CreateIndex(
                name: "ix_passkey_challenge_user_id",
                schema: "identity",
                table: "passkey_challenge",
                column: "user_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "native_transfer",
                schema: "chain");

            migrationBuilder.DropTable(
                name: "passkey",
                schema: "identity");

            migrationBuilder.DropTable(
                name: "passkey_challenge",
                schema: "identity");

            migrationBuilder.DropTable(
                name: "native_watch_address",
                schema: "chain");

            migrationBuilder.DeleteData(
                schema: "catalog",
                table: "asset",
                keyColumn: "asset_id",
                keyValue: 10001);

            migrationBuilder.DeleteData(
                schema: "catalog",
                table: "asset",
                keyColumn: "asset_id",
                keyValue: 10002);

            migrationBuilder.DeleteData(
                schema: "catalog",
                table: "blockchain_network",
                keyColumn: "network_id",
                keyValue: (short)4);

            migrationBuilder.DeleteData(
                schema: "catalog",
                table: "blockchain_network",
                keyColumn: "network_id",
                keyValue: (short)5);
        }
    }
}
