using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace KanbanStudio.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddBoardTables : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "name",
                table: "boards",
                type: "character varying(100)",
                maxLength: 100,
                nullable: false,
                defaultValue: "Kanban Studio");

            migrationBuilder.AddUniqueConstraint(
                name: "AK_users_id_tenant_id",
                table: "users",
                columns: new[] { "id", "tenant_id" });

            migrationBuilder.AddUniqueConstraint(
                name: "AK_boards_id_tenant_id",
                table: "boards",
                columns: new[] { "id", "tenant_id" });

            migrationBuilder.CreateTable(
                name: "board_columns",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    tenant_id = table.Column<long>(type: "bigint", nullable: false),
                    board_id = table.Column<long>(type: "bigint", nullable: false),
                    public_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    title = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    position = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false, collation: "C"),
                    wip_limit = table.Column<int>(type: "integer", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_board_columns", x => x.id);
                    table.UniqueConstraint("AK_board_columns_id_board_id", x => new { x.id, x.board_id });
                    table.CheckConstraint("CK_board_columns_wip_limit", "wip_limit > 0");
                    table.ForeignKey(
                        name: "FK_board_columns_boards",
                        columns: x => new { x.board_id, x.tenant_id },
                        principalTable: "boards",
                        principalColumns: new[] { "id", "tenant_id" },
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "chat_sessions",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    tenant_id = table.Column<long>(type: "bigint", nullable: false),
                    board_id = table.Column<long>(type: "bigint", nullable: false),
                    user_id = table.Column<long>(type: "bigint", nullable: false),
                    title = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_chat_sessions", x => x.id);
                    table.UniqueConstraint("AK_chat_sessions_id_tenant_id", x => new { x.id, x.tenant_id });
                    table.ForeignKey(
                        name: "FK_chat_sessions_boards",
                        columns: x => new { x.board_id, x.tenant_id },
                        principalTable: "boards",
                        principalColumns: new[] { "id", "tenant_id" },
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_chat_sessions_users",
                        columns: x => new { x.user_id, x.tenant_id },
                        principalTable: "users",
                        principalColumns: new[] { "id", "tenant_id" },
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "cards",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    tenant_id = table.Column<long>(type: "bigint", nullable: false),
                    board_id = table.Column<long>(type: "bigint", nullable: false),
                    column_id = table.Column<long>(type: "bigint", nullable: false),
                    public_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    title = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    details = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false, defaultValue: ""),
                    position = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false, collation: "C"),
                    priority = table.Column<short>(type: "smallint", nullable: true),
                    assignee_id = table.Column<long>(type: "bigint", nullable: true),
                    due_date = table.Column<DateOnly>(type: "date", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_cards", x => x.id);
                    table.CheckConstraint("CK_cards_priority", "priority BETWEEN 1 AND 4");
                    table.ForeignKey(
                        name: "FK_cards_board_columns",
                        columns: x => new { x.column_id, x.board_id },
                        principalTable: "board_columns",
                        principalColumns: new[] { "id", "board_id" });
                    table.ForeignKey(
                        name: "FK_cards_boards",
                        columns: x => new { x.board_id, x.tenant_id },
                        principalTable: "boards",
                        principalColumns: new[] { "id", "tenant_id" },
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_cards_users_assignee",
                        columns: x => new { x.assignee_id, x.tenant_id },
                        principalTable: "users",
                        principalColumns: new[] { "id", "tenant_id" },
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "chat_messages",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    tenant_id = table.Column<long>(type: "bigint", nullable: false),
                    session_id = table.Column<long>(type: "bigint", nullable: false),
                    role = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    content = table.Column<string>(type: "text", nullable: false),
                    prompt_tokens = table.Column<int>(type: "integer", nullable: true),
                    candidates_tokens = table.Column<int>(type: "integer", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_chat_messages", x => x.id);
                    table.CheckConstraint("CK_chat_messages_role", "role IN ('user', 'assistant')");
                    table.ForeignKey(
                        name: "FK_chat_messages_chat_sessions",
                        columns: x => new { x.session_id, x.tenant_id },
                        principalTable: "chat_sessions",
                        principalColumns: new[] { "id", "tenant_id" },
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "UQ_board_columns_board_id_public_id",
                table: "board_columns",
                columns: new[] { "board_id", "public_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_cards_assignee_id",
                table: "cards",
                column: "assignee_id",
                filter: "assignee_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "UQ_cards_board_id_public_id",
                table: "cards",
                columns: new[] { "board_id", "public_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_chat_messages_session_id_id",
                table: "chat_messages",
                columns: new[] { "session_id", "id" });

            migrationBuilder.CreateIndex(
                name: "IX_chat_sessions_board_id",
                table: "chat_sessions",
                column: "board_id");

            migrationBuilder.CreateIndex(
                name: "IX_chat_sessions_user_id_updated_at",
                table: "chat_sessions",
                columns: new[] { "user_id", "updated_at" },
                descending: new[] { false, true });

            // The rest is what EF Core cannot express. Positions are checked at commit, so one transaction can swap two
            // rows; deleting a user clears only assignee_id, because tenant_id cannot be null.
            migrationBuilder.Sql("""
                ALTER TABLE board_columns ADD CONSTRAINT "UQ_board_columns_board_id_position"
                    UNIQUE (board_id, position) DEFERRABLE INITIALLY DEFERRED;
                ALTER TABLE cards ADD CONSTRAINT "UQ_cards_column_id_position"
                    UNIQUE (column_id, position) DEFERRABLE INITIALLY DEFERRED;
                ALTER TABLE cards DROP CONSTRAINT "FK_cards_users_assignee";
                ALTER TABLE cards ADD CONSTRAINT "FK_cards_users_assignee" FOREIGN KEY (assignee_id, tenant_id)
                    REFERENCES users (id, tenant_id) ON DELETE SET NULL (assignee_id);
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "cards");

            migrationBuilder.DropTable(
                name: "chat_messages");

            migrationBuilder.DropTable(
                name: "board_columns");

            migrationBuilder.DropTable(
                name: "chat_sessions");

            migrationBuilder.DropUniqueConstraint(
                name: "AK_users_id_tenant_id",
                table: "users");

            migrationBuilder.DropUniqueConstraint(
                name: "AK_boards_id_tenant_id",
                table: "boards");

            migrationBuilder.DropColumn(
                name: "name",
                table: "boards");
        }
    }
}
