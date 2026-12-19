using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MyDataAdministrator.Infrastructure.Persistence.Sqlite.Migrations
{
    /// <inheritdoc />
    public partial class InitialCreate : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "connection_profiles",
                columns: table => new
                {
                    id = table.Column<string>(type: "TEXT", nullable: false),
                    name = table.Column<string>(type: "TEXT", nullable: false),
                    connector_id = table.Column<string>(type: "TEXT", nullable: false),
                    environment = table.Column<string>(type: "TEXT", nullable: false),
                    authentication_kind = table.Column<string>(type: "TEXT", nullable: false),
                    endpoint = table.Column<string>(type: "TEXT", nullable: false),
                    database_or_catalog = table.Column<string>(type: "TEXT", nullable: true),
                    user_name = table.Column<string>(type: "TEXT", nullable: true),
                    secret_provider = table.Column<string>(type: "TEXT", nullable: true),
                    secret_key = table.Column<string>(type: "TEXT", nullable: true),
                    is_read_only = table.Column<bool>(type: "INTEGER", nullable: false, defaultValue: false),
                    require_tls = table.Column<bool>(type: "INTEGER", nullable: false, defaultValue: true),
                    connect_timeout_seconds = table.Column<int>(type: "INTEGER", nullable: false, defaultValue: 15),
                    created_at_utc = table.Column<string>(type: "TEXT", nullable: false),
                    updated_at_utc = table.Column<string>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_connection_profiles", x => x.id);
                    table.CheckConstraint("ck_connection_profiles_is_read_only", "is_read_only IN (0,1)");
                    table.CheckConstraint("ck_connection_profiles_require_tls", "require_tls IN (0,1)");
                });

            migrationBuilder.CreateIndex(
                name: "ix_connection_profiles_name",
                table: "connection_profiles",
                column: "name");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "connection_profiles");
        }
    }
}
