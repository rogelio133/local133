using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Local133.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class NotificationPreferencesSummaries : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "SummariesAndRewards",
                table: "NotificationPreferences",
                type: "bit",
                nullable: false,
                // Las filas que ya existen quedan encendidas, como el valor por defecto de la preferencia (9.4).
                defaultValue: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "SummariesAndRewards",
                table: "NotificationPreferences");
        }
    }
}
