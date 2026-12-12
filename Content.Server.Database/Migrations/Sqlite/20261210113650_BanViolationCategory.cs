using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Content.Server.Database.Migrations.Sqlite
{
    /// <inheritdoc />
    public partial class BanViolationCategory : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ban_category",
                columns: table => new
                {
                    ban_category_id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    ban_id = table.Column<int>(type: "INTEGER", nullable: false),
                    violation_category = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ban_category", x => x.ban_category_id);
                    table.ForeignKey(
                        name: "FK_ban_category_ban_ban_id",
                        column: x => x.ban_id,
                        principalTable: "ban",
                        principalColumn: "ban_id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "ban_violation_category",
                columns: table => new
                {
                    ban_violation_category_id = table.Column<string>(type: "TEXT", nullable: false),
                    title = table.Column<string>(type: "TEXT", nullable: false),
                    sort_order = table.Column<int>(type: "INTEGER", nullable: false),
                    selectable = table.Column<bool>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ban_violation_category", x => x.ban_violation_category_id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ban_category_ban_id_violation_category",
                table: "ban_category",
                columns: new[] { "ban_id", "violation_category" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ban_category_violation_category",
                table: "ban_category",
                column: "violation_category");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ban_category");

            migrationBuilder.DropTable(
                name: "ban_violation_category");
        }
    }
}
