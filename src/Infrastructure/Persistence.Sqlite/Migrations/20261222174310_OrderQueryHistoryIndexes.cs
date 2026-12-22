using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MyDataAdministrator.Infrastructure.Persistence.Sqlite.Migrations
{
    /// <inheritdoc />
    public partial class OrderQueryHistoryIndexes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_query_history_connection_id",
                table: "query_history");

            migrationBuilder.DropIndex(
                name: "ix_query_history_executed_at_utc",
                table: "query_history");

            migrationBuilder.CreateIndex(
                name: "ix_query_history_connection_id",
                table: "query_history",
                columns: new[] { "connection_id", "executed_at_utc", "id" });

            migrationBuilder.CreateIndex(
                name: "ix_query_history_executed_at_utc",
                table: "query_history",
                columns: new[] { "executed_at_utc", "id" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_query_history_connection_id",
                table: "query_history");

            migrationBuilder.DropIndex(
                name: "ix_query_history_executed_at_utc",
                table: "query_history");

            migrationBuilder.CreateIndex(
                name: "ix_query_history_connection_id",
                table: "query_history",
                column: "connection_id");

            migrationBuilder.CreateIndex(
                name: "ix_query_history_executed_at_utc",
                table: "query_history",
                column: "executed_at_utc");
        }
    }
}
