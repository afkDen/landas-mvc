using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Landas.Web.Data.Migrations
{
    /// <inheritdoc />
    public partial class TidySettings : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "WeatherNotices");

            migrationBuilder.DropCheckConstraint(
                name: "CK_UserSettings_TextSize",
                table: "UserSettings");

            migrationBuilder.DropColumn(
                name: "HighContrast",
                table: "UserSettings");

            migrationBuilder.DropColumn(
                name: "TextSize",
                table: "UserSettings");

            migrationBuilder.DropColumn(
                name: "Theme",
                table: "UserSettings");

            migrationBuilder.DropColumn(
                name: "Vibration",
                table: "UserSettings");

            migrationBuilder.DropColumn(
                name: "Voice",
                table: "UserSettings");

            migrationBuilder.DropColumn(
                name: "CheckInAskedAt",
                table: "HatidShares");

            migrationBuilder.CreateIndex(
                name: "IX_ActivityLogs_ActorId_At",
                table: "ActivityLogs",
                columns: new[] { "ActorId", "At" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_ActivityLogs_ActorId_At",
                table: "ActivityLogs");

            migrationBuilder.AddColumn<bool>(
                name: "HighContrast",
                table: "UserSettings",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<int>(
                name: "TextSize",
                table: "UserSettings",
                type: "int",
                nullable: false,
                defaultValue: 100);

            migrationBuilder.AddColumn<string>(
                name: "Theme",
                table: "UserSettings",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "Auto");

            migrationBuilder.AddColumn<bool>(
                name: "Vibration",
                table: "UserSettings",
                type: "bit",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<bool>(
                name: "Voice",
                table: "UserSettings",
                type: "bit",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "CheckInAskedAt",
                table: "HatidShares",
                type: "datetimeoffset",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "WeatherNotices",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    AreaCode = table.Column<string>(type: "nvarchar(10)", maxLength: 10, nullable: false),
                    SetById = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Mode = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    Source = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: false),
                    Until = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_WeatherNotices", x => x.Id);
                    table.ForeignKey(
                        name: "FK_WeatherNotices_Areas_AreaCode",
                        column: x => x.AreaCode,
                        principalTable: "Areas",
                        principalColumn: "Code",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_WeatherNotices_AspNetUsers_SetById",
                        column: x => x.SetById,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id");
                });

            migrationBuilder.AddCheckConstraint(
                name: "CK_UserSettings_TextSize",
                table: "UserSettings",
                sql: "[TextSize] BETWEEN 100 AND 200");

            migrationBuilder.CreateIndex(
                name: "IX_WeatherNotices_AreaCode",
                table: "WeatherNotices",
                column: "AreaCode");

            migrationBuilder.CreateIndex(
                name: "IX_WeatherNotices_SetById",
                table: "WeatherNotices",
                column: "SetById");

            migrationBuilder.CreateIndex(
                name: "IX_WeatherNotices_Until",
                table: "WeatherNotices",
                column: "Until");
        }
    }
}
