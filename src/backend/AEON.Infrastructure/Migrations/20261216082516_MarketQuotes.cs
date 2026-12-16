using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AEON.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class MarketQuotes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "market_feed_state",
                schema: "analytics",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false),
                    last_attempt_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    last_success_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    next_attempt_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    failures = table.Column<int>(type: "integer", nullable: false),
                    error = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_market_feed_state", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "market_quote",
                schema: "analytics",
                columns: table => new
                {
                    coin_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    usd = table.Column<decimal>(type: "numeric(28,12)", precision: 28, scale: 12, nullable: false),
                    rub = table.Column<decimal>(type: "numeric(28,12)", precision: 28, scale: 12, nullable: false),
                    change24h = table.Column<decimal>(type: "numeric(18,8)", precision: 18, scale: 8, nullable: true),
                    fetched_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_market_quote", x => new { x.coin_id, x.at });
                    table.CheckConstraint("ck_market_price", "usd > 0 AND rub > 0");
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "market_feed_state",
                schema: "analytics");

            migrationBuilder.DropTable(
                name: "market_quote",
                schema: "analytics");
        }
    }
}
