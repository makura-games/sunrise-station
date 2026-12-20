using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Content.Server.Database._Sunrise.Migrations.Postgres
{
    /// <inheritdoc />
    public partial class SunrisePlayerSettingsTelemetry : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "sunrise_player_settings_snapshot",
                columns: table => new
                {
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    last_seen_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_sunrise_player_settings_snapshot", x => x.user_id);
                });

            migrationBuilder.CreateTable(
                name: "sunrise_player_setting",
                columns: table => new
                {
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    setting = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    value = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_sunrise_player_setting", x => new { x.user_id, x.setting });
                    table.ForeignKey(
                        name: "FK_sunrise_player_setting_sunrise_player_settings_snapshot_use~",
                        column: x => x.user_id,
                        principalTable: "sunrise_player_settings_snapshot",
                        principalColumn: "user_id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_sunrise_player_setting_setting_value",
                table: "sunrise_player_setting",
                columns: new[] { "setting", "value" });

            migrationBuilder.CreateIndex(
                name: "IX_sunrise_player_settings_snapshot_last_seen_utc",
                table: "sunrise_player_settings_snapshot",
                column: "last_seen_utc");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "sunrise_player_setting");

            migrationBuilder.DropTable(
                name: "sunrise_player_settings_snapshot");
        }
    }
}
