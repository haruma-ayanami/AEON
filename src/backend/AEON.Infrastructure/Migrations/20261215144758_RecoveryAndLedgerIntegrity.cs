using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AEON.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class RecoveryAndLedgerIntegrity : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string[]>(
                name: "recovery_code_hashes",
                schema: "identity",
                table: "app_user",
                type: "text[]",
                nullable: false,
                defaultValue: new string[0]);
            migrationBuilder.Sql("""
                DO $$
                BEGIN
                    IF EXISTS (
                        SELECT a.account_id FROM funds.ledger_account a
                        LEFT JOIN funds.ledger_entry e ON e.account_id = a.account_id
                        GROUP BY a.account_id, a.balance
                        HAVING a.balance <> COALESCE(sum(e.amount), 0)
                    ) THEN
                        RAISE EXCEPTION 'Existing ledger account/posting mismatch' USING ERRCODE = '23514';
                    END IF;
                END;
                $$;

                CREATE FUNCTION funds.check_account_postings() RETURNS trigger LANGUAGE plpgsql AS $$
                DECLARE
                    actual numeric;
                    posted numeric;
                BEGIN
                    SELECT balance INTO actual FROM funds.ledger_account WHERE account_id = NEW.account_id;
                    SELECT COALESCE(sum(amount), 0) INTO posted
                        FROM funds.ledger_entry WHERE account_id = NEW.account_id;
                    IF actual IS NULL OR actual <> posted THEN
                        RAISE EXCEPTION 'Ledger account/posting mismatch %', NEW.account_id USING ERRCODE = '23514';
                    END IF;
                    RETURN NULL;
                END;
                $$;
                CREATE CONSTRAINT TRIGGER account_matches_postings
                    AFTER INSERT OR UPDATE ON funds.ledger_account
                    DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION funds.check_account_postings();
                CREATE CONSTRAINT TRIGGER postings_match_account
                    AFTER INSERT ON funds.ledger_entry
                    DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION funds.check_account_postings();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DROP TRIGGER postings_match_account ON funds.ledger_entry;
                DROP TRIGGER account_matches_postings ON funds.ledger_account;
                DROP FUNCTION funds.check_account_postings();
                """);
            migrationBuilder.DropColumn(
                name: "recovery_code_hashes",
                schema: "identity",
                table: "app_user");
        }
    }
}
