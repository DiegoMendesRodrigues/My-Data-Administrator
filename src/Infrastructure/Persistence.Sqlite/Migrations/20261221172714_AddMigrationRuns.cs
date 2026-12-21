using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MyDataAdministrator.Infrastructure.Persistence.Sqlite.Migrations
{
    /// <inheritdoc />
    public partial class AddMigrationRuns : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "migration_runs",
                columns: table => new
                {
                    id = table.Column<string>(type: "TEXT", nullable: false),
                    connection_id = table.Column<string>(type: "TEXT", nullable: true),
                    started_at_utc = table.Column<string>(type: "TEXT", nullable: false),
                    status = table.Column<string>(type: "TEXT", nullable: false),
                    steps_total = table.Column<int>(type: "INTEGER", nullable: false),
                    steps_applied = table.Column<int>(type: "INTEGER", nullable: false),
                    destructive = table.Column<bool>(type: "INTEGER", nullable: false),
                    script_hash = table.Column<string>(type: "TEXT", nullable: false),
                    error_code = table.Column<string>(type: "TEXT", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_migration_runs", x => x.id);
                    table.CheckConstraint("ck_migration_runs_destructive", "destructive IN (0,1)");
                    table.ForeignKey(
                        name: "FK_migration_runs_connection_profiles_connection_id",
                        column: x => x.connection_id,
                        principalTable: "connection_profiles",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateIndex(
                name: "ix_migration_runs_connection_id",
                table: "migration_runs",
                column: "connection_id");

            migrationBuilder.CreateIndex(
                name: "ix_migration_runs_started_at_utc",
                table: "migration_runs",
                column: "started_at_utc");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "migration_runs");
        }
    }
}
