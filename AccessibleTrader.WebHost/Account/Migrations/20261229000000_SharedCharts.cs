using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AccessibleTrader.WebHost.Account.Migrations
{
    /// <inheritdoc />
    public partial class SharedCharts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Shared charts (docs/SHARED_CHARTS_DESIGN.md): one row a link, kept so a link outlives
            // a restart; the update log keeps each chart's newest lines (SharedChartHub.LogLinesKept).
            migrationBuilder.CreateTable(
                name: "SharedChartChanges",
                columns: table => new
                {
                    Id = table.Column<long>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    ShareId = table.Column<string>(type: "TEXT", maxLength: 32, nullable: false),
                    AtUtc = table.Column<DateTimeOffset>(type: "TEXT", nullable: false),
                    Sentence = table.Column<string>(type: "TEXT", maxLength: 500, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SharedChartChanges", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "SharedCharts",
                columns: table => new
                {
                    Id = table.Column<string>(type: "TEXT", maxLength: 32, nullable: false),
                    OwnerId = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false),
                    OwnerName = table.Column<string>(type: "TEXT", maxLength: 30, nullable: false),
                    FormJson = table.Column<string>(type: "TEXT", nullable: false),
                    CreatedUtc = table.Column<DateTimeOffset>(type: "TEXT", nullable: false),
                    ChangedUtc = table.Column<DateTimeOffset>(type: "TEXT", nullable: false),
                    StoppedUtc = table.Column<DateTimeOffset>(type: "TEXT", nullable: true),
                    TakenDown = table.Column<bool>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SharedCharts", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_SharedChartChanges_ShareId",
                table: "SharedChartChanges",
                column: "ShareId");

            migrationBuilder.CreateIndex(
                name: "IX_SharedCharts_OwnerId",
                table: "SharedCharts",
                column: "OwnerId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "SharedChartChanges");

            migrationBuilder.DropTable(
                name: "SharedCharts");
        }
    }
}
