using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace KanbanStudio.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddTenants : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_boards_users_user_id",
                table: "boards");

            migrationBuilder.RenameColumn(
                name: "user_id",
                table: "boards",
                newName: "tenant_id");

            migrationBuilder.RenameIndex(
                name: "IX_boards_user_id",
                table: "boards",
                newName: "IX_boards_tenant_id");

            migrationBuilder.AddColumn<long>(
                name: "tenant_id",
                table: "users",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.CreateTable(
                name: "tenants",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    name = table.Column<string>(type: "text", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_tenants", x => x.id);
                });

            // Existing rows: give every user a tenant of its own, reusing the user's id as the tenant id.
            // boards.tenant_id (renamed from user_id above) then already points at the right tenant.
            migrationBuilder.Sql("""
                INSERT INTO tenants (id, name, created_at)
                    SELECT id, username || '''s workspace', created_at FROM users;
                UPDATE users SET tenant_id = id;
                SELECT setval(pg_get_serial_sequence('tenants', 'id'), COALESCE(MAX(id), 0) + 1, false) FROM tenants;
                """);

            migrationBuilder.CreateIndex(
                name: "IX_users_tenant_id",
                table: "users",
                column: "tenant_id");

            migrationBuilder.AddForeignKey(
                name: "FK_boards_tenants_tenant_id",
                table: "boards",
                column: "tenant_id",
                principalTable: "tenants",
                principalColumn: "id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_users_tenants_tenant_id",
                table: "users",
                column: "tenant_id",
                principalTable: "tenants",
                principalColumn: "id",
                onDelete: ReferentialAction.Cascade);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_boards_tenants_tenant_id",
                table: "boards");

            migrationBuilder.DropForeignKey(
                name: "FK_users_tenants_tenant_id",
                table: "users");

            migrationBuilder.DropTable(
                name: "tenants");

            migrationBuilder.DropIndex(
                name: "IX_users_tenant_id",
                table: "users");

            migrationBuilder.DropColumn(
                name: "tenant_id",
                table: "users");

            migrationBuilder.RenameColumn(
                name: "tenant_id",
                table: "boards",
                newName: "user_id");

            migrationBuilder.RenameIndex(
                name: "IX_boards_tenant_id",
                table: "boards",
                newName: "IX_boards_user_id");

            migrationBuilder.AddForeignKey(
                name: "FK_boards_users_user_id",
                table: "boards",
                column: "user_id",
                principalTable: "users",
                principalColumn: "id",
                onDelete: ReferentialAction.Cascade);
        }
    }
}
