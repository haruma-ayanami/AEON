using System;
using System.Net;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AEON.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class InitialBackend : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "identity");

            migrationBuilder.EnsureSchema(
                name: "catalog");

            migrationBuilder.EnsureSchema(
                name: "chain");

            migrationBuilder.AlterDatabase()
                .Annotation("Npgsql:PostgresExtension:citext", ",,");

            migrationBuilder.CreateTable(
                name: "app_user",
                schema: "identity",
                columns: table => new
                {
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    email = table.Column<string>(type: "citext", nullable: false),
                    nickname = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    password_hash = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    email_verified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    last_login_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    locked_until = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    failed_login_count = table.Column<short>(type: "smallint", nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_app_user", x => x.user_id);
                    table.CheckConstraint("ck_user_status", "status IN ('PENDING_VERIFICATION','ACTIVE','BLOCKED','DELETED')");
                });

            migrationBuilder.CreateTable(
                name: "blockchain_network",
                schema: "catalog",
                columns: table => new
                {
                    network_id = table.Column<short>(type: "smallint", nullable: false),
                    code = table.Column<string>(type: "text", nullable: false),
                    name = table.Column<string>(type: "text", nullable: false),
                    family = table.Column<string>(type: "text", nullable: false),
                    chain_id = table.Column<long>(type: "bigint", nullable: true),
                    is_testnet = table.Column<bool>(type: "boolean", nullable: false),
                    is_active = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_blockchain_network", x => x.network_id);
                    table.CheckConstraint("ck_network_chain", "(family = 'EVM') = (chain_id IS NOT NULL)");
                });

            migrationBuilder.CreateTable(
                name: "user_session",
                schema: "identity",
                columns: table => new
                {
                    session_id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    refresh_token_hash = table.Column<string>(type: "char(64)", nullable: false),
                    ip_address = table.Column<IPAddress>(type: "inet", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    last_activity_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    revoked_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    revoke_reason = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_user_session", x => x.session_id);
                    table.ForeignKey(
                        name: "fk_user_session_app_user_user_id",
                        column: x => x.user_id,
                        principalSchema: "identity",
                        principalTable: "app_user",
                        principalColumn: "user_id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "asset",
                schema: "catalog",
                columns: table => new
                {
                    asset_id = table.Column<int>(type: "integer", nullable: false),
                    network_id = table.Column<short>(type: "smallint", nullable: false),
                    symbol = table.Column<string>(type: "text", nullable: false),
                    name = table.Column<string>(type: "text", nullable: false),
                    asset_type = table.Column<string>(type: "text", nullable: false),
                    decimals = table.Column<short>(type: "smallint", nullable: false),
                    contract_address = table.Column<string>(type: "text", nullable: true),
                    is_active = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_asset", x => x.asset_id);
                    table.CheckConstraint("ck_asset_contract", "(asset_type = 'NATIVE') = (contract_address IS NULL)");
                    table.CheckConstraint("ck_asset_decimals", "decimals BETWEEN 0 AND 18");
                    table.ForeignKey(
                        name: "fk_asset_blockchain_network_network_id",
                        column: x => x.network_id,
                        principalSchema: "catalog",
                        principalTable: "blockchain_network",
                        principalColumn: "network_id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "wallet",
                schema: "chain",
                columns: table => new
                {
                    wallet_id = table.Column<Guid>(type: "uuid", nullable: false),
                    owner_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    network_id = table.Column<short>(type: "smallint", nullable: false),
                    label = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    custody_type = table.Column<string>(type: "text", nullable: false),
                    purpose = table.Column<string>(type: "text", nullable: false),
                    status = table.Column<string>(type: "text", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_wallet", x => x.wallet_id);
                    table.CheckConstraint("ck_wallet_type", "purpose = 'USER' AND custody_type = 'NON_CUSTODIAL'");
                    table.ForeignKey(
                        name: "fk_wallet_app_user_owner_user_id",
                        column: x => x.owner_user_id,
                        principalSchema: "identity",
                        principalTable: "app_user",
                        principalColumn: "user_id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_wallet_blockchain_network_network_id",
                        column: x => x.network_id,
                        principalSchema: "catalog",
                        principalTable: "blockchain_network",
                        principalColumn: "network_id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.InsertData(
                schema: "catalog",
                table: "blockchain_network",
                columns: new[] { "network_id", "chain_id", "code", "family", "is_active", "is_testnet", "name" },
                values: new object[] { (short)1, 11155111L, "ETH_SEPOLIA", "EVM", true, true, "Ethereum Sepolia" });

            migrationBuilder.InsertData(
                schema: "catalog",
                table: "asset",
                columns: new[] { "asset_id", "asset_type", "contract_address", "decimals", "is_active", "name", "network_id", "symbol" },
                values: new object[] { 1, "NATIVE", null, (short)18, true, "Ether", (short)1, "ETH" });

            migrationBuilder.CreateIndex(
                name: "ix_app_user_email",
                schema: "identity",
                table: "app_user",
                column: "email",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_app_user_nickname",
                schema: "identity",
                table: "app_user",
                column: "nickname",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_asset_network_id",
                schema: "catalog",
                table: "asset",
                column: "network_id",
                unique: true,
                filter: "asset_type = 'NATIVE'");

            migrationBuilder.CreateIndex(
                name: "ix_asset_network_id_contract_address",
                schema: "catalog",
                table: "asset",
                columns: new[] { "network_id", "contract_address" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_asset_network_id_symbol",
                schema: "catalog",
                table: "asset",
                columns: new[] { "network_id", "symbol" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_blockchain_network_chain_id",
                schema: "catalog",
                table: "blockchain_network",
                column: "chain_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_blockchain_network_code",
                schema: "catalog",
                table: "blockchain_network",
                column: "code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_user_session_refresh_token_hash",
                schema: "identity",
                table: "user_session",
                column: "refresh_token_hash",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_user_session_user_id",
                schema: "identity",
                table: "user_session",
                column: "user_id");

            migrationBuilder.CreateIndex(
                name: "ix_wallet_network_id",
                schema: "chain",
                table: "wallet",
                column: "network_id");

            migrationBuilder.CreateIndex(
                name: "ix_wallet_owner_user_id_created_at",
                schema: "chain",
                table: "wallet",
                columns: new[] { "owner_user_id", "created_at" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "asset",
                schema: "catalog");

            migrationBuilder.DropTable(
                name: "user_session",
                schema: "identity");

            migrationBuilder.DropTable(
                name: "wallet",
                schema: "chain");

            migrationBuilder.DropTable(
                name: "app_user",
                schema: "identity");

            migrationBuilder.DropTable(
                name: "blockchain_network",
                schema: "catalog");
        }
    }
}
