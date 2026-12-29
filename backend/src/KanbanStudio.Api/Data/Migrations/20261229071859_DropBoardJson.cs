using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KanbanStudio.Api.Data.Migrations
{
    /// <summary>
    /// Removes board_json, which nothing uses since release R3, and lets a tenant have several boards
    /// (docs/DB_MIGRATION_PLAN.md, release R4). R2 needs the column, so R3 must be fully deployed before this runs.
    /// </summary>
    public partial class DropBoardJson : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_boards_tenant_id",
                table: "boards");

            migrationBuilder.CreateIndex(
                name: "IX_boards_tenant_id",
                table: "boards",
                column: "tenant_id");

            // Written by hand: the EF Core model has not had this column since MakeBoardJsonNullable.
            migrationBuilder.Sql("ALTER TABLE boards DROP COLUMN board_json;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // As MakeBoardJsonNullable left it. The old content is gone; the board itself is in the tables.
            migrationBuilder.Sql("""
                ALTER TABLE boards ADD COLUMN board_json jsonb DEFAULT '{"columns":[],"cards":{}}';
                """);

            migrationBuilder.DropIndex(
                name: "IX_boards_tenant_id",
                table: "boards");

            migrationBuilder.CreateIndex(
                name: "IX_boards_tenant_id",
                table: "boards",
                column: "tenant_id",
                unique: true);
        }
    }
}
