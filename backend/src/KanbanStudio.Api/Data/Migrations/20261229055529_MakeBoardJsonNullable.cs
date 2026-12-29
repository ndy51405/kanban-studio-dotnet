using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KanbanStudio.Api.Data.Migrations
{
    /// <summary>
    /// Lets the app stop writing board_json (docs/DB_MIGRATION_PLAN.md, release R3). EF Core wanted to drop the column,
    /// but R2 still uses it while R3 starts, and after going back to R2; release R4 drops it.
    /// </summary>
    public partial class MakeBoardJsonNullable : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // The default is for R2: it cannot load a board whose board_json is null, which boards made by R3 would be.
            // The xmin columns EF Core also wanted to add are left out: every PostgreSQL table already has one.
            migrationBuilder.Sql("""
                ALTER TABLE boards
                    ALTER COLUMN board_json DROP NOT NULL,
                    ALTER COLUMN board_json SET DEFAULT '{"columns":[],"cards":{}}';
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                UPDATE boards SET board_json = DEFAULT WHERE board_json IS NULL;
                ALTER TABLE boards
                    ALTER COLUMN board_json SET NOT NULL,
                    ALTER COLUMN board_json DROP DEFAULT;
                """);
        }
    }
}
