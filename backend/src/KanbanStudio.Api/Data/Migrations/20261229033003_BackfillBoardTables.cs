using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KanbanStudio.Api.Data.Migrations
{
    /// <summary>
    /// Fills board_columns and cards from board_json, so the app can read them (docs/DB_MIGRATION_PLAN.md, release R2).
    /// </summary>
    public partial class BackfillBoardTables : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                -- Hold back board writes, not reads, until the commit. R1 also writes boards first, so this cannot deadlock.
                LOCK TABLE boards IN SHARE ROW EXCLUSIVE MODE;

                -- The same keys as OrderKey.At.
                CREATE FUNCTION pg_temp.order_key(n int) RETURNS text LANGUAGE sql IMMUTABLE AS $$
                    SELECT CASE WHEN n < 62 THEN 'a' || substr(d, n + 1, 1)
                                ELSE 'b' || substr(d, (n - 62) / 62 + 1, 1) || substr(d, (n - 62) % 62 + 1, 1) END
                    FROM (VALUES ('0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz')) v(d)
                $$;

                -- Rebuild everything from board_json. Nothing writes priority, assignee_id, due_date or wip_limit yet.
                DELETE FROM cards;
                DELETE FROM board_columns;

                INSERT INTO board_columns (tenant_id, board_id, public_id, title, position, created_at, updated_at)
                SELECT b.tenant_id, b.id, c.value->>'id', c.value->>'title',
                       pg_temp.order_key(c.ordinality::int - 1), b.updated_at, b.updated_at
                FROM boards b, jsonb_array_elements(b.board_json->'columns') WITH ORDINALITY c;

                INSERT INTO cards (tenant_id, board_id, column_id, public_id, title, details, position, created_at, updated_at)
                SELECT b.tenant_id, b.id, bc.id, x.value, k.card->>'title', k.card->>'details',
                       pg_temp.order_key(x.ordinality::int - 1), b.updated_at, b.updated_at
                FROM boards b
                CROSS JOIN LATERAL jsonb_array_elements(b.board_json->'columns') c
                JOIN board_columns bc ON bc.board_id = b.id AND bc.public_id = c.value->>'id'
                CROSS JOIN LATERAL jsonb_array_elements_text(c.value->'cardIds') WITH ORDINALITY x
                CROSS JOIN LATERAL (SELECT b.board_json->'cards'->x.value AS card) k;

                -- Build the JSON back from the tables. If any board differs, stop and roll the whole migration back.
                DO $$
                DECLARE bad bigint;
                BEGIN
                    SELECT count(*) INTO bad
                    FROM boards b
                    WHERE b.board_json IS DISTINCT FROM jsonb_build_object(
                        'columns', (SELECT coalesce(jsonb_agg(jsonb_build_object(
                                'id', bc.public_id, 'title', bc.title,
                                'cardIds', (SELECT coalesce(jsonb_agg(ca.public_id ORDER BY ca.position), '[]')
                                            FROM cards ca WHERE ca.column_id = bc.id)) ORDER BY bc.position), '[]')
                            FROM board_columns bc WHERE bc.board_id = b.id),
                        'cards', (SELECT coalesce(jsonb_object_agg(ca.public_id, jsonb_build_object(
                                'id', ca.public_id, 'title', ca.title, 'details', ca.details)), '{}')
                            FROM cards ca WHERE ca.board_id = b.id));
                    IF bad > 0 THEN
                        RAISE EXCEPTION 'backfill mismatch on % board(s)', bad;
                    END IF;
                END $$;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Nothing to undo: board_json is unchanged, and R1 keeps the filled tables up to date.
        }
    }
}
