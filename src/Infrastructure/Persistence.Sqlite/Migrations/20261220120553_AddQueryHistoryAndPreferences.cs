using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MyDataAdministrator.Infrastructure.Persistence.Sqlite.Migrations
{
    /// <inheritdoc />
    public partial class AddQueryHistoryAndPreferences : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "preferences",
                columns: table => new
                {
                    key = table.Column<string>(type: "TEXT", nullable: false),
                    value = table.Column<string>(type: "TEXT", nullable: false),
                    updated_at_utc = table.Column<string>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_preferences", x => x.key);
                });

            migrationBuilder.CreateTable(
                name: "query_history",
                columns: table => new
                {
                    id = table.Column<string>(type: "TEXT", nullable: false),
                    connection_id = table.Column<string>(type: "TEXT", nullable: true),
                    connector_id = table.Column<string>(type: "TEXT", nullable: false),
                    sql_text = table.Column<string>(type: "TEXT", nullable: true),
                    sql_hash = table.Column<string>(type: "TEXT", nullable: false),
                    text_truncated = table.Column<bool>(type: "INTEGER", nullable: false, defaultValue: false),
                    statement_count = table.Column<int>(type: "INTEGER", nullable: false, defaultValue: 1),
                    outcome = table.Column<string>(type: "TEXT", nullable: false),
                    duration_ms = table.Column<long>(type: "INTEGER", nullable: false),
                    rows_affected = table.Column<long>(type: "INTEGER", nullable: true),
                    error_code = table.Column<string>(type: "TEXT", nullable: true),
                    executed_at_utc = table.Column<string>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_query_history", x => x.id);
                    table.CheckConstraint("ck_query_history_text_truncated", "text_truncated IN (0,1)");
                    table.ForeignKey(
                        name: "FK_query_history_connection_profiles_connection_id",
                        column: x => x.connection_id,
                        principalTable: "connection_profiles",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateIndex(
                name: "ix_query_history_connection_id",
                table: "query_history",
                column: "connection_id");

            migrationBuilder.CreateIndex(
                name: "ix_query_history_executed_at_utc",
                table: "query_history",
                column: "executed_at_utc");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "preferences");

            migrationBuilder.DropTable(
                name: "query_history");
        }
    }
}
