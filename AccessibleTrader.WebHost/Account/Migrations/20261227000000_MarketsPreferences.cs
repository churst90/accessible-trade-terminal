using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AccessibleTrader.WebHost.Account.Migrations
{
    /// <inheritdoc />
    public partial class MarketsPreferences : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Null until the account makes its first markets choice; read as the defaults (no email).
            migrationBuilder.AddColumn<string>(
                name: "MarketsPreferences",
                table: "AspNetUsers",
                type: "TEXT",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "MarketsPreferences",
                table: "AspNetUsers");
        }
    }
}
