using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MyDataAdministrator.Infrastructure.Persistence.Sqlite.Migrations
{
    /// <inheritdoc />
    public partial class AddProjects : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "favorite_objects",
                columns: table => new
                {
                    id = table.Column<string>(type: "TEXT", nullable: false),
                    connection_id = table.Column<string>(type: "TEXT", nullable: false),
                    database_name = table.Column<string>(type: "TEXT", nullable: false, defaultValue: ""),
                    object_id = table.Column<string>(type: "TEXT", nullable: false),
                    kind = table.Column<string>(type: "TEXT", nullable: false),
                    display_name = table.Column<string>(type: "TEXT", nullable: false),
                    label = table.Column<string>(type: "TEXT", nullable: false),
                    folder = table.Column<string>(type: "TEXT", nullable: false, defaultValue: "")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_favorite_objects", x => x.id);
                    table.ForeignKey(
                        name: "FK_favorite_objects_connection_profiles_connection_id",
                        column: x => x.connection_id,
                        principalTable: "connection_profiles",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "projects",
                columns: table => new
                {
                    id = table.Column<string>(type: "TEXT", nullable: false),
                    name = table.Column<string>(type: "TEXT", nullable: false),
                    root_path = table.Column<string>(type: "TEXT", nullable: false),
                    opened_at_utc = table.Column<string>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_projects", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "git_trusts",
                columns: table => new
                {
                    project_id = table.Column<string>(type: "TEXT", nullable: false),
                    config_hash = table.Column<string>(type: "TEXT", nullable: false),
                    approved_at_utc = table.Column<string>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_git_trusts", x => x.project_id);
                    table.ForeignKey(
                        name: "FK_git_trusts_projects_project_id",
                        column: x => x.project_id,
                        principalTable: "projects",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "project_connections",
                columns: table => new
                {
                    project_id = table.Column<string>(type: "TEXT", nullable: false),
                    alias = table.Column<string>(type: "TEXT", nullable: false),
                    connection_id = table.Column<string>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_project_connections", x => new { x.project_id, x.alias });
                    table.ForeignKey(
                        name: "FK_project_connections_connection_profiles_connection_id",
                        column: x => x.connection_id,
                        principalTable: "connection_profiles",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_project_connections_projects_project_id",
                        column: x => x.project_id,
                        principalTable: "projects",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "script_bookmarks",
                columns: table => new
                {
                    id = table.Column<string>(type: "TEXT", nullable: false),
                    project_id = table.Column<string>(type: "TEXT", nullable: false),
                    relative_path = table.Column<string>(type: "TEXT", nullable: false),
                    line = table.Column<int>(type: "INTEGER", nullable: false),
                    line_hash = table.Column<string>(type: "TEXT", nullable: false),
                    label = table.Column<string>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_script_bookmarks", x => x.id);
                    table.ForeignKey(
                        name: "FK_script_bookmarks_projects_project_id",
                        column: x => x.project_id,
                        principalTable: "projects",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_favorite_objects_object",
                table: "favorite_objects",
                columns: new[] { "connection_id", "database_name", "object_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_project_connections_connection_id",
                table: "project_connections",
                column: "connection_id");

            migrationBuilder.CreateIndex(
                name: "ix_projects_root_path",
                table: "projects",
                column: "root_path",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_script_bookmarks_file",
                table: "script_bookmarks",
                columns: new[] { "project_id", "relative_path" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "favorite_objects");

            migrationBuilder.DropTable(
                name: "git_trusts");

            migrationBuilder.DropTable(
                name: "project_connections");

            migrationBuilder.DropTable(
                name: "script_bookmarks");

            migrationBuilder.DropTable(
                name: "projects");
        }
    }
}
