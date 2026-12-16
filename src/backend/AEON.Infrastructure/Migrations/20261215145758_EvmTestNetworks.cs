using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace AEON.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class EvmTestNetworks : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "explorer_tx_url",
                schema: "catalog",
                table: "blockchain_network",
                type: "text",
                nullable: true);

            migrationBuilder.UpdateData(
                schema: "catalog",
                table: "blockchain_network",
                keyColumn: "network_id",
                keyValue: (short)1,
                column: "explorer_tx_url",
                value: "https://sepolia.etherscan.io/tx/{hash}");

            migrationBuilder.InsertData(
                schema: "catalog",
                table: "blockchain_network",
                columns: new[] { "network_id", "chain_id", "code", "explorer_tx_url", "family", "is_active", "is_testnet", "name" },
                values: new object[,]
                {
                    { (short)2, 80002L, "POLYGON_AMOY", "https://amoy.polygonscan.com/tx/{hash}", "EVM", true, true, "Polygon Amoy" },
                    { (short)3, 97L, "BSC_TESTNET", "https://testnet.bscscan.com/tx/{hash}", "EVM", true, true, "BNB Smart Chain Testnet" }
                });

            migrationBuilder.InsertData(
                schema: "catalog",
                table: "asset",
                columns: new[] { "asset_id", "asset_type", "contract_address", "decimals", "is_active", "name", "network_id", "symbol" },
                values: new object[,]
                {
                    { 2, "NATIVE", null, (short)18, true, "POL", (short)2, "POL" },
                    { 3, "NATIVE", null, (short)18, true, "BNB", (short)3, "BNB" }
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DeleteData(
                schema: "catalog",
                table: "asset",
                keyColumn: "asset_id",
                keyValue: 2);

            migrationBuilder.DeleteData(
                schema: "catalog",
                table: "asset",
                keyColumn: "asset_id",
                keyValue: 3);

            migrationBuilder.DeleteData(
                schema: "catalog",
                table: "blockchain_network",
                keyColumn: "network_id",
                keyValue: (short)2);

            migrationBuilder.DeleteData(
                schema: "catalog",
                table: "blockchain_network",
                keyColumn: "network_id",
                keyValue: (short)3);

            migrationBuilder.DropColumn(
                name: "explorer_tx_url",
                schema: "catalog",
                table: "blockchain_network");
        }
    }
}
