using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AEON.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class PreferencesAndPayments : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "attempts",
                schema: "notify",
                table: "notification",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "emailed_at",
                schema: "notify",
                table: "notification",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "email_alerts_since",
                schema: "identity",
                table: "app_user",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "terms_accepted_at",
                schema: "identity",
                table: "app_user",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "terms_version",
                schema: "identity",
                table: "app_user",
                type: "text",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "user_payment_detail",
                schema: "p2p",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    label = table.Column<string>(type: "text", nullable: false),
                    method = table.Column<string>(type: "text", nullable: false),
                    protected_data = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_user_payment_detail", x => x.id);
                    table.ForeignKey(
                        name: "fk_user_payment_detail_app_user_user_id",
                        column: x => x.user_id,
                        principalSchema: "identity",
                        principalTable: "app_user",
                        principalColumn: "user_id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_notification_created_at",
                schema: "notify",
                table: "notification",
                column: "created_at",
                filter: "emailed_at IS NULL AND attempts < 3");

            migrationBuilder.CreateIndex(
                name: "ix_user_payment_detail_user_id_label",
                schema: "p2p",
                table: "user_payment_detail",
                columns: new[] { "user_id", "label" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "user_payment_detail",
                schema: "p2p");

            migrationBuilder.DropIndex(
                name: "ix_notification_created_at",
                schema: "notify",
                table: "notification");

            migrationBuilder.DropColumn(
                name: "attempts",
                schema: "notify",
                table: "notification");

            migrationBuilder.DropColumn(
                name: "emailed_at",
                schema: "notify",
                table: "notification");

            migrationBuilder.DropColumn(
                name: "email_alerts_since",
                schema: "identity",
                table: "app_user");

            migrationBuilder.DropColumn(
                name: "terms_accepted_at",
                schema: "identity",
                table: "app_user");

            migrationBuilder.DropColumn(
                name: "terms_version",
                schema: "identity",
                table: "app_user");
        }
    }
}
