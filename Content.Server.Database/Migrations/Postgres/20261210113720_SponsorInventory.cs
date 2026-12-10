using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Content.Server.Database.Migrations.Postgres
{
    /// <inheritdoc />
    public partial class SponsorInventory : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ban_category",
                columns: table => new
                {
                    ban_category_id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    ban_id = table.Column<int>(type: "integer", nullable: false),
                    violation_category = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false)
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
                    ban_violation_category_id = table.Column<string>(type: "text", nullable: false),
                    title = table.Column<string>(type: "text", nullable: false),
                    sort_order = table.Column<int>(type: "integer", nullable: false),
                    selectable = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ban_violation_category", x => x.ban_violation_category_id);
                });

            migrationBuilder.CreateTable(
                name: "sponsor_inventory_profile",
                columns: table => new
                {
                    player_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    slot = table.Column<int>(type: "integer", nullable: false),
                    profile_json = table.Column<string>(type: "text", nullable: false),
                    revision = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_sponsor_inventory_profile", x => new { x.player_user_id, x.slot });
                    table.ForeignKey(
                        name: "FK_sponsor_inventory_profile_player_player_id",
                        column: x => x.player_user_id,
                        principalTable: "player",
                        principalColumn: "user_id",
                        onDelete: ReferentialAction.Cascade);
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

            migrationBuilder.CreateIndex(
                name: "IX_sponsor_inventory_profile_player_user_id",
                table: "sponsor_inventory_profile",
                column: "player_user_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ban_category");

            migrationBuilder.DropTable(
                name: "ban_violation_category");

            migrationBuilder.DropTable(
                name: "sponsor_inventory_profile");
        }
    }
}
