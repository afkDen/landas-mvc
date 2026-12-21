using System;
using Microsoft.EntityFrameworkCore.Migrations;
using NetTopologySuite.Geometries;

#nullable disable

namespace Landas.Web.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddPublicPlaces : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "HatidSubscribers");

            migrationBuilder.AddColumn<Point>(
                name: "PublicLocation",
                table: "Reports",
                type: "geography",
                nullable: true);

            // The same rounding as ReportRules.ToPublicPlace, except that a spot right between two squares may go the other way.
            migrationBuilder.Sql("""
                UPDATE Reports SET PublicLocation = geography::Point(
                    ROUND(ROUND(Location.Lat / 0.0002, 0) * 0.0002, 5),
                    ROUND(ROUND(Location.Long / 0.0002, 0) * 0.0002, 5), 4326);
                """);

            migrationBuilder.AlterColumn<Point>(
                name: "PublicLocation",
                table: "Reports",
                type: "geography",
                nullable: false,
                oldClrType: typeof(Point),
                oldType: "geography",
                oldNullable: true);

            migrationBuilder.Sql("CREATE SPATIAL INDEX SIX_Reports_PublicLocation ON Reports (PublicLocation);");

            migrationBuilder.AddColumn<Guid>(
                name: "UploadedById",
                table: "ReportPhotos",
                type: "uniqueidentifier",
                nullable: true);

            // Nobody wrote down who sent a photo until now. The reporter is right for nearly all of them.
            migrationBuilder.Sql("""
                UPDATE p SET UploadedById = r.ReporterId FROM ReportPhotos p JOIN Reports r ON r.Id = p.ReportId;
                """);

            migrationBuilder.Sql("UPDATE Facilities SET Status = 'Unknown' WHERE Status = 'PlannedClosure';");

            migrationBuilder.CreateIndex(
                name: "IX_ReportPhotos_UploadedById",
                table: "ReportPhotos",
                column: "UploadedById");

            migrationBuilder.AddForeignKey(
                name: "FK_ReportPhotos_AspNetUsers_UploadedById",
                table: "ReportPhotos",
                column: "UploadedById",
                principalTable: "AspNetUsers",
                principalColumn: "Id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_ReportPhotos_AspNetUsers_UploadedById",
                table: "ReportPhotos");

            migrationBuilder.DropIndex(
                name: "IX_ReportPhotos_UploadedById",
                table: "ReportPhotos");

            migrationBuilder.Sql("DROP INDEX SIX_Reports_PublicLocation ON Reports;");

            migrationBuilder.DropColumn(
                name: "PublicLocation",
                table: "Reports");

            migrationBuilder.DropColumn(
                name: "UploadedById",
                table: "ReportPhotos");

            migrationBuilder.CreateTable(
                name: "HatidSubscribers",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ShareId = table.Column<string>(type: "varchar(22)", unicode: false, maxLength: 22, nullable: false, collation: "Latin1_General_100_BIN2"),
                    Auth = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Endpoint = table.Column<string>(type: "varchar(1024)", unicode: false, maxLength: 1024, nullable: false, collation: "Latin1_General_100_BIN2"),
                    P256dh = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Role = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_HatidSubscribers", x => x.Id);
                    table.CheckConstraint("CK_HatidSubscribers_Https", "[Endpoint] LIKE 'https://%'");
                    table.ForeignKey(
                        name: "FK_HatidSubscribers_HatidShares_ShareId",
                        column: x => x.ShareId,
                        principalTable: "HatidShares",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_HatidSubscribers_ShareId_Endpoint",
                table: "HatidSubscribers",
                columns: new[] { "ShareId", "Endpoint" },
                unique: true);
        }
    }
}
