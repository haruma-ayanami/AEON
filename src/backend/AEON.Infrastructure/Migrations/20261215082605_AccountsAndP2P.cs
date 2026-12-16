using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace AEON.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AccountsAndP2P : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "analytics");

            migrationBuilder.EnsureSchema(
                name: "system");

            migrationBuilder.EnsureSchema(
                name: "p2p");

            migrationBuilder.EnsureSchema(
                name: "funds");

            migrationBuilder.EnsureSchema(
                name: "notify");

            migrationBuilder.AddColumn<Guid>(
                name: "security_stamp",
                schema: "identity",
                table: "user_session",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.AddColumn<string>(
                name: "blocked_reason",
                schema: "identity",
                table: "app_user",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "is_demo",
                schema: "identity",
                table: "app_user",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<short>(
                name: "kyc_level",
                schema: "identity",
                table: "app_user",
                type: "smallint",
                nullable: false,
                defaultValue: (short)0);

            migrationBuilder.AddColumn<long>(
                name: "last_totp_step",
                schema: "identity",
                table: "app_user",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddColumn<string>(
                name: "role",
                schema: "identity",
                table: "app_user",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "USER");

            migrationBuilder.AddColumn<Guid>(
                name: "security_stamp",
                schema: "identity",
                table: "app_user",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.AddColumn<string>(
                name: "totp_secret",
                schema: "identity",
                table: "app_user",
                type: "text",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "address_risk_label",
                schema: "analytics",
                columns: table => new
                {
                    address = table.Column<string>(type: "text", nullable: false),
                    reason = table.Column<string>(type: "text", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_address_risk_label", x => x.address);
                });

            migrationBuilder.CreateTable(
                name: "audit_log",
                schema: "system",
                columns: table => new
                {
                    audit_id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    action = table.Column<string>(type: "text", nullable: false),
                    resource_id = table.Column<Guid>(type: "uuid", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_audit_log", x => x.audit_id);
                });

            migrationBuilder.CreateTable(
                name: "kyc_verification",
                schema: "identity",
                columns: table => new
                {
                    verification_id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    name_protected = table.Column<string>(type: "text", nullable: false),
                    country = table.Column<string>(type: "text", nullable: false),
                    status = table.Column<string>(type: "text", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    reviewer_id = table.Column<Guid>(type: "uuid", nullable: true),
                    reason = table.Column<string>(type: "text", nullable: true),
                    reviewed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_kyc_verification", x => x.verification_id);
                    table.ForeignKey(
                        name: "fk_kyc_verification_app_user_user_id",
                        column: x => x.user_id,
                        principalSchema: "identity",
                        principalTable: "app_user",
                        principalColumn: "user_id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ledger_account",
                schema: "funds",
                columns: table => new
                {
                    account_id = table.Column<Guid>(type: "uuid", nullable: false),
                    owner_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    asset_id = table.Column<int>(type: "integer", nullable: false),
                    account_type = table.Column<string>(type: "text", nullable: false),
                    balance = table.Column<decimal>(type: "numeric(38,18)", precision: 38, scale: 18, nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_ledger_account", x => x.account_id);
                    table.CheckConstraint("ck_account_owner", "(account_type = 'USER_MAIN') = (owner_user_id IS NOT NULL)");
                    table.CheckConstraint("ck_balance_nonnegative", "account_type = 'SYSTEM_CUSTODY' OR balance >= 0");
                    table.ForeignKey(
                        name: "fk_ledger_account_app_user_owner_user_id",
                        column: x => x.owner_user_id,
                        principalSchema: "identity",
                        principalTable: "app_user",
                        principalColumn: "user_id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_ledger_account_asset_asset_id",
                        column: x => x.asset_id,
                        principalSchema: "catalog",
                        principalTable: "asset",
                        principalColumn: "asset_id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "notification",
                schema: "notify",
                columns: table => new
                {
                    notification_id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(type: "text", nullable: false),
                    title = table.Column<string>(type: "text", nullable: false),
                    body = table.Column<string>(type: "text", nullable: false),
                    resource_id = table.Column<Guid>(type: "uuid", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    read_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_notification", x => x.notification_id);
                    table.ForeignKey(
                        name: "fk_notification_app_user_user_id",
                        column: x => x.user_id,
                        principalSchema: "identity",
                        principalTable: "app_user",
                        principalColumn: "user_id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "offer",
                schema: "p2p",
                columns: table => new
                {
                    offer_id = table.Column<Guid>(type: "uuid", nullable: false),
                    owner_id = table.Column<Guid>(type: "uuid", nullable: false),
                    asset_id = table.Column<int>(type: "integer", nullable: false),
                    fiat_code = table.Column<string>(type: "text", nullable: false),
                    side = table.Column<string>(type: "text", nullable: false),
                    method = table.Column<string>(type: "text", nullable: false),
                    terms = table.Column<string>(type: "text", nullable: false),
                    encrypted_details = table.Column<string>(type: "text", nullable: true),
                    price = table.Column<decimal>(type: "numeric(38,18)", precision: 38, scale: 18, nullable: false),
                    total_amount = table.Column<decimal>(type: "numeric(38,18)", precision: 38, scale: 18, nullable: false),
                    available_amount = table.Column<decimal>(type: "numeric(38,18)", precision: 38, scale: 18, nullable: false),
                    min_order_fiat = table.Column<decimal>(type: "numeric(24,4)", precision: 24, scale: 4, nullable: false),
                    max_order_fiat = table.Column<decimal>(type: "numeric(24,4)", precision: 24, scale: 4, nullable: false),
                    payment_window_min = table.Column<int>(type: "integer", nullable: false),
                    status = table.Column<string>(type: "text", nullable: false),
                    request_id = table.Column<Guid>(type: "uuid", nullable: false),
                    request_hash = table.Column<string>(type: "text", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_offer", x => x.offer_id);
                    table.CheckConstraint("ck_offer_inventory", "price > 0 AND total_amount > 0 AND available_amount BETWEEN 0 AND total_amount");
                    table.CheckConstraint("ck_offer_limit", "min_order_fiat > 0 AND max_order_fiat >= min_order_fiat AND payment_window_min BETWEEN 15 AND 60");
                    table.CheckConstraint("ck_offer_side", "side IN ('BUY','SELL') AND (side <> 'SELL' OR encrypted_details IS NOT NULL)");
                    table.CheckConstraint("ck_offer_status", "status IN ('ACTIVE','PAUSED','BLOCKED','CLOSED')");
                    table.ForeignKey(
                        name: "fk_offer_app_user_owner_id",
                        column: x => x.owner_id,
                        principalSchema: "identity",
                        principalTable: "app_user",
                        principalColumn: "user_id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_offer_asset_asset_id",
                        column: x => x.asset_id,
                        principalSchema: "catalog",
                        principalTable: "asset",
                        principalColumn: "asset_id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "deal",
                schema: "p2p",
                columns: table => new
                {
                    deal_id = table.Column<Guid>(type: "uuid", nullable: false),
                    deal_number = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                    offer_id = table.Column<Guid>(type: "uuid", nullable: false),
                    buyer_id = table.Column<Guid>(type: "uuid", nullable: false),
                    seller_id = table.Column<Guid>(type: "uuid", nullable: false),
                    taker_id = table.Column<Guid>(type: "uuid", nullable: false),
                    request_id = table.Column<Guid>(type: "uuid", nullable: false),
                    request_hash = table.Column<string>(type: "text", nullable: false),
                    amount = table.Column<decimal>(type: "numeric(38,18)", precision: 38, scale: 18, nullable: false),
                    fiat_amount = table.Column<decimal>(type: "numeric(24,4)", precision: 24, scale: 4, nullable: false),
                    price = table.Column<decimal>(type: "numeric(38,18)", precision: 38, scale: 18, nullable: false),
                    method = table.Column<string>(type: "text", nullable: false),
                    encrypted_details = table.Column<string>(type: "text", nullable: false),
                    status = table.Column<string>(type: "text", nullable: false),
                    cancel_reason = table.Column<string>(type: "text", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    payment_deadline_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    paid_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    completed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    cancelled_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_deal", x => x.deal_id);
                    table.CheckConstraint("ck_deal_amount", "amount > 0 AND price > 0 AND fiat_amount > 0");
                    table.CheckConstraint("ck_deal_parties", "buyer_id <> seller_id AND taker_id IN (buyer_id, seller_id)");
                    table.CheckConstraint("ck_deal_state", "status IN ('ESCROW_LOCKED','PAYMENT_SENT','DISPUTE','COMPLETED','CANCELLED') AND (status = 'COMPLETED') = (completed_at IS NOT NULL) AND (status = 'CANCELLED') = (cancel_reason IS NOT NULL)");
                    table.ForeignKey(
                        name: "fk_deal_app_user_buyer_id",
                        column: x => x.buyer_id,
                        principalSchema: "identity",
                        principalTable: "app_user",
                        principalColumn: "user_id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_deal_app_user_seller_id",
                        column: x => x.seller_id,
                        principalSchema: "identity",
                        principalTable: "app_user",
                        principalColumn: "user_id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_deal_offer_offer_id",
                        column: x => x.offer_id,
                        principalSchema: "p2p",
                        principalTable: "offer",
                        principalColumn: "offer_id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "chat_message",
                schema: "p2p",
                columns: table => new
                {
                    message_id = table.Column<Guid>(type: "uuid", nullable: false),
                    deal_id = table.Column<Guid>(type: "uuid", nullable: false),
                    sender_id = table.Column<Guid>(type: "uuid", nullable: false),
                    request_id = table.Column<Guid>(type: "uuid", nullable: false),
                    body = table.Column<string>(type: "text", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_chat_message", x => x.message_id);
                    table.ForeignKey(
                        name: "fk_chat_message_app_user_sender_id",
                        column: x => x.sender_id,
                        principalSchema: "identity",
                        principalTable: "app_user",
                        principalColumn: "user_id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_chat_message_deal_deal_id",
                        column: x => x.deal_id,
                        principalSchema: "p2p",
                        principalTable: "deal",
                        principalColumn: "deal_id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "deal_feedback",
                schema: "p2p",
                columns: table => new
                {
                    feedback_id = table.Column<Guid>(type: "uuid", nullable: false),
                    deal_id = table.Column<Guid>(type: "uuid", nullable: false),
                    author_id = table.Column<Guid>(type: "uuid", nullable: false),
                    recipient_id = table.Column<Guid>(type: "uuid", nullable: false),
                    rating = table.Column<string>(type: "text", nullable: false),
                    comment = table.Column<string>(type: "text", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_deal_feedback", x => x.feedback_id);
                    table.CheckConstraint("ck_feedback_sides", "author_id <> recipient_id AND rating IN ('POSITIVE','NEGATIVE')");
                    table.ForeignKey(
                        name: "fk_deal_feedback_app_user_author_id",
                        column: x => x.author_id,
                        principalSchema: "identity",
                        principalTable: "app_user",
                        principalColumn: "user_id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_deal_feedback_app_user_recipient_id",
                        column: x => x.recipient_id,
                        principalSchema: "identity",
                        principalTable: "app_user",
                        principalColumn: "user_id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_deal_feedback_deal_deal_id",
                        column: x => x.deal_id,
                        principalSchema: "p2p",
                        principalTable: "deal",
                        principalColumn: "deal_id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "deal_status_history",
                schema: "p2p",
                columns: table => new
                {
                    history_id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    deal_id = table.Column<Guid>(type: "uuid", nullable: false),
                    from_status = table.Column<string>(type: "text", nullable: true),
                    to_status = table.Column<string>(type: "text", nullable: false),
                    actor_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    reason = table.Column<string>(type: "text", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_deal_status_history", x => x.history_id);
                    table.ForeignKey(
                        name: "fk_deal_status_history_app_user_actor_user_id",
                        column: x => x.actor_user_id,
                        principalSchema: "identity",
                        principalTable: "app_user",
                        principalColumn: "user_id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_deal_status_history_deal_deal_id",
                        column: x => x.deal_id,
                        principalSchema: "p2p",
                        principalTable: "deal",
                        principalColumn: "deal_id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "dispute",
                schema: "p2p",
                columns: table => new
                {
                    dispute_id = table.Column<Guid>(type: "uuid", nullable: false),
                    deal_id = table.Column<Guid>(type: "uuid", nullable: false),
                    opened_by = table.Column<Guid>(type: "uuid", nullable: false),
                    description = table.Column<string>(type: "text", nullable: false),
                    status = table.Column<string>(type: "text", nullable: false),
                    arbiter_id = table.Column<Guid>(type: "uuid", nullable: true),
                    resolution = table.Column<string>(type: "text", nullable: true),
                    resolution_comment = table.Column<string>(type: "text", nullable: true),
                    opened_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    resolved_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_dispute", x => x.dispute_id);
                    table.CheckConstraint("ck_dispute_state", "(status = 'RESOLVED') = (resolution IS NOT NULL AND resolved_at IS NOT NULL)");
                    table.ForeignKey(
                        name: "fk_dispute_app_user_arbiter_id",
                        column: x => x.arbiter_id,
                        principalSchema: "identity",
                        principalTable: "app_user",
                        principalColumn: "user_id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_dispute_app_user_opened_by",
                        column: x => x.opened_by,
                        principalSchema: "identity",
                        principalTable: "app_user",
                        principalColumn: "user_id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_dispute_deal_deal_id",
                        column: x => x.deal_id,
                        principalSchema: "p2p",
                        principalTable: "deal",
                        principalColumn: "deal_id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ledger_journal",
                schema: "funds",
                columns: table => new
                {
                    journal_id = table.Column<Guid>(type: "uuid", nullable: false),
                    asset_id = table.Column<int>(type: "integer", nullable: false),
                    idempotency_key = table.Column<string>(type: "text", nullable: false),
                    operation = table.Column<string>(type: "text", nullable: false),
                    description = table.Column<string>(type: "text", nullable: false),
                    request_hash = table.Column<string>(type: "text", nullable: true),
                    deal_id = table.Column<Guid>(type: "uuid", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_ledger_journal", x => x.journal_id);
                    table.ForeignKey(
                        name: "fk_ledger_journal_asset_asset_id",
                        column: x => x.asset_id,
                        principalSchema: "catalog",
                        principalTable: "asset",
                        principalColumn: "asset_id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_ledger_journal_deals_deal_id",
                        column: x => x.deal_id,
                        principalSchema: "p2p",
                        principalTable: "deal",
                        principalColumn: "deal_id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "escrow",
                schema: "p2p",
                columns: table => new
                {
                    escrow_id = table.Column<Guid>(type: "uuid", nullable: false),
                    deal_id = table.Column<Guid>(type: "uuid", nullable: false),
                    lock_journal_id = table.Column<Guid>(type: "uuid", nullable: false),
                    settle_journal_id = table.Column<Guid>(type: "uuid", nullable: true),
                    amount = table.Column<decimal>(type: "numeric(38,18)", precision: 38, scale: 18, nullable: false),
                    status = table.Column<string>(type: "text", nullable: false),
                    locked_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    settled_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_escrow", x => x.escrow_id);
                    table.CheckConstraint("ck_escrow_state", "amount > 0 AND status IN ('LOCKED','RELEASED','REFUNDED') AND (status = 'LOCKED') = (settle_journal_id IS NULL)");
                    table.ForeignKey(
                        name: "fk_escrow_deal_deal_id",
                        column: x => x.deal_id,
                        principalSchema: "p2p",
                        principalTable: "deal",
                        principalColumn: "deal_id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_escrow_ledger_journal_lock_journal_id",
                        column: x => x.lock_journal_id,
                        principalSchema: "funds",
                        principalTable: "ledger_journal",
                        principalColumn: "journal_id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_escrow_ledger_journal_settle_journal_id",
                        column: x => x.settle_journal_id,
                        principalSchema: "funds",
                        principalTable: "ledger_journal",
                        principalColumn: "journal_id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ledger_entry",
                schema: "funds",
                columns: table => new
                {
                    entry_id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    journal_id = table.Column<Guid>(type: "uuid", nullable: false),
                    account_id = table.Column<Guid>(type: "uuid", nullable: false),
                    amount = table.Column<decimal>(type: "numeric(38,18)", precision: 38, scale: 18, nullable: false),
                    balance_after = table.Column<decimal>(type: "numeric(38,18)", precision: 38, scale: 18, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_ledger_entry", x => x.entry_id);
                    table.CheckConstraint("ck_nonzero_entry", "amount <> 0");
                    table.ForeignKey(
                        name: "fk_ledger_entry_ledger_account_account_id",
                        column: x => x.account_id,
                        principalSchema: "funds",
                        principalTable: "ledger_account",
                        principalColumn: "account_id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_ledger_entry_ledger_journal_journal_id",
                        column: x => x.journal_id,
                        principalSchema: "funds",
                        principalTable: "ledger_journal",
                        principalColumn: "journal_id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_audit_log_actor_id",
                schema: "system",
                table: "audit_log",
                column: "actor_id");

            migrationBuilder.CreateIndex(
                name: "ix_chat_message_deal_id_created_at",
                schema: "p2p",
                table: "chat_message",
                columns: new[] { "deal_id", "created_at" });

            migrationBuilder.CreateIndex(
                name: "ix_chat_message_deal_id_sender_id_request_id",
                schema: "p2p",
                table: "chat_message",
                columns: new[] { "deal_id", "sender_id", "request_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_chat_message_sender_id",
                schema: "p2p",
                table: "chat_message",
                column: "sender_id");

            migrationBuilder.CreateIndex(
                name: "ix_deal_buyer_id",
                schema: "p2p",
                table: "deal",
                column: "buyer_id");

            migrationBuilder.CreateIndex(
                name: "ix_deal_deal_number",
                schema: "p2p",
                table: "deal",
                column: "deal_number",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_deal_offer_id",
                schema: "p2p",
                table: "deal",
                column: "offer_id");

            migrationBuilder.CreateIndex(
                name: "ix_deal_seller_id",
                schema: "p2p",
                table: "deal",
                column: "seller_id");

            migrationBuilder.CreateIndex(
                name: "ix_deal_status_payment_deadline_at",
                schema: "p2p",
                table: "deal",
                columns: new[] { "status", "payment_deadline_at" });

            migrationBuilder.CreateIndex(
                name: "ix_deal_taker_id_request_id",
                schema: "p2p",
                table: "deal",
                columns: new[] { "taker_id", "request_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_deal_feedback_author_id",
                schema: "p2p",
                table: "deal_feedback",
                column: "author_id");

            migrationBuilder.CreateIndex(
                name: "ix_deal_feedback_deal_id_author_id",
                schema: "p2p",
                table: "deal_feedback",
                columns: new[] { "deal_id", "author_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_deal_feedback_recipient_id",
                schema: "p2p",
                table: "deal_feedback",
                column: "recipient_id");

            migrationBuilder.CreateIndex(
                name: "ix_deal_status_history_actor_user_id",
                schema: "p2p",
                table: "deal_status_history",
                column: "actor_user_id");

            migrationBuilder.CreateIndex(
                name: "ix_deal_status_history_deal_id",
                schema: "p2p",
                table: "deal_status_history",
                column: "deal_id");

            migrationBuilder.CreateIndex(
                name: "ix_dispute_arbiter_id",
                schema: "p2p",
                table: "dispute",
                column: "arbiter_id");

            migrationBuilder.CreateIndex(
                name: "ix_dispute_deal_id",
                schema: "p2p",
                table: "dispute",
                column: "deal_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_dispute_opened_by",
                schema: "p2p",
                table: "dispute",
                column: "opened_by");

            migrationBuilder.CreateIndex(
                name: "ix_escrow_deal_id",
                schema: "p2p",
                table: "escrow",
                column: "deal_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_escrow_lock_journal_id",
                schema: "p2p",
                table: "escrow",
                column: "lock_journal_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_escrow_settle_journal_id",
                schema: "p2p",
                table: "escrow",
                column: "settle_journal_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_kyc_verification_user_id",
                schema: "identity",
                table: "kyc_verification",
                column: "user_id",
                unique: true,
                filter: "status = 'PENDING'");

            migrationBuilder.CreateIndex(
                name: "ix_ledger_account_asset_id",
                schema: "funds",
                table: "ledger_account",
                column: "asset_id");

            migrationBuilder.CreateIndex(
                name: "ix_ledger_account_owner_user_id_asset_id_account_type",
                schema: "funds",
                table: "ledger_account",
                columns: new[] { "owner_user_id", "asset_id", "account_type" },
                unique: true)
                .Annotation("Npgsql:NullsDistinct", false);

            migrationBuilder.CreateIndex(
                name: "ix_ledger_entry_account_id_created_at",
                schema: "funds",
                table: "ledger_entry",
                columns: new[] { "account_id", "created_at" });

            migrationBuilder.CreateIndex(
                name: "ix_ledger_entry_journal_id_account_id",
                schema: "funds",
                table: "ledger_entry",
                columns: new[] { "journal_id", "account_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_ledger_journal_asset_id",
                schema: "funds",
                table: "ledger_journal",
                column: "asset_id");

            migrationBuilder.CreateIndex(
                name: "ix_ledger_journal_deal_id",
                schema: "funds",
                table: "ledger_journal",
                column: "deal_id");

            migrationBuilder.CreateIndex(
                name: "ix_ledger_journal_idempotency_key",
                schema: "funds",
                table: "ledger_journal",
                column: "idempotency_key",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_notification_user_id_created_at",
                schema: "notify",
                table: "notification",
                columns: new[] { "user_id", "created_at" });

            migrationBuilder.CreateIndex(
                name: "ix_offer_asset_id",
                schema: "p2p",
                table: "offer",
                column: "asset_id");

            migrationBuilder.CreateIndex(
                name: "ix_offer_owner_id_request_id",
                schema: "p2p",
                table: "offer",
                columns: new[] { "owner_id", "request_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_offer_status_side_price",
                schema: "p2p",
                table: "offer",
                columns: new[] { "status", "side", "price" });
            migrationBuilder.Sql("""
                CREATE FUNCTION funds.check_journal() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                    IF NOT EXISTS (
                        SELECT j.journal_id FROM funds.ledger_journal j
                        JOIN funds.ledger_entry e ON e.journal_id = j.journal_id
                        JOIN funds.ledger_account a ON a.account_id = e.account_id
                        WHERE j.journal_id = NEW.journal_id
                        GROUP BY j.journal_id
                        HAVING count(*) >= 2 AND sum(e.amount) = 0 AND bool_and(a.asset_id = j.asset_id)
                    ) THEN
                        RAISE EXCEPTION 'Unbalanced ledger journal %', NEW.journal_id USING ERRCODE = '23514';
                    END IF;
                    RETURN NULL;
                END;
                $$;
                CREATE CONSTRAINT TRIGGER journal_balanced AFTER INSERT ON funds.ledger_journal
                    DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION funds.check_journal();
                CREATE CONSTRAINT TRIGGER entry_balanced AFTER INSERT ON funds.ledger_entry
                    DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION funds.check_journal();

                CREATE FUNCTION funds.reject_ledger_change() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                    RAISE EXCEPTION 'Ledger history is append-only' USING ERRCODE = '23514';
                END;
                $$;
                CREATE TRIGGER journal_immutable BEFORE UPDATE OR DELETE ON funds.ledger_journal
                    FOR EACH ROW EXECUTE FUNCTION funds.reject_ledger_change();
                CREATE TRIGGER entry_immutable BEFORE UPDATE OR DELETE ON funds.ledger_entry
                    FOR EACH ROW EXECUTE FUNCTION funds.reject_ledger_change();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DROP TRIGGER journal_balanced ON funds.ledger_journal;
                DROP TRIGGER entry_balanced ON funds.ledger_entry;
                DROP TRIGGER journal_immutable ON funds.ledger_journal;
                DROP TRIGGER entry_immutable ON funds.ledger_entry;
                DROP FUNCTION funds.check_journal();
                DROP FUNCTION funds.reject_ledger_change();
                """);
            migrationBuilder.DropTable(
                name: "address_risk_label",
                schema: "analytics");

            migrationBuilder.DropTable(
                name: "audit_log",
                schema: "system");

            migrationBuilder.DropTable(
                name: "chat_message",
                schema: "p2p");

            migrationBuilder.DropTable(
                name: "deal_feedback",
                schema: "p2p");

            migrationBuilder.DropTable(
                name: "deal_status_history",
                schema: "p2p");

            migrationBuilder.DropTable(
                name: "dispute",
                schema: "p2p");

            migrationBuilder.DropTable(
                name: "escrow",
                schema: "p2p");

            migrationBuilder.DropTable(
                name: "kyc_verification",
                schema: "identity");

            migrationBuilder.DropTable(
                name: "ledger_entry",
                schema: "funds");

            migrationBuilder.DropTable(
                name: "notification",
                schema: "notify");

            migrationBuilder.DropTable(
                name: "ledger_account",
                schema: "funds");

            migrationBuilder.DropTable(
                name: "ledger_journal",
                schema: "funds");

            migrationBuilder.DropTable(
                name: "deal",
                schema: "p2p");

            migrationBuilder.DropTable(
                name: "offer",
                schema: "p2p");

            migrationBuilder.DropColumn(
                name: "security_stamp",
                schema: "identity",
                table: "user_session");

            migrationBuilder.DropColumn(
                name: "blocked_reason",
                schema: "identity",
                table: "app_user");

            migrationBuilder.DropColumn(
                name: "is_demo",
                schema: "identity",
                table: "app_user");

            migrationBuilder.DropColumn(
                name: "kyc_level",
                schema: "identity",
                table: "app_user");

            migrationBuilder.DropColumn(
                name: "last_totp_step",
                schema: "identity",
                table: "app_user");

            migrationBuilder.DropColumn(
                name: "role",
                schema: "identity",
                table: "app_user");

            migrationBuilder.DropColumn(
                name: "security_stamp",
                schema: "identity",
                table: "app_user");

            migrationBuilder.DropColumn(
                name: "totp_secret",
                schema: "identity",
                table: "app_user");
        }
    }
}
