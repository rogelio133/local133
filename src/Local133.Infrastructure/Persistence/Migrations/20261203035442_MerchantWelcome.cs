using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Local133.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class MerchantWelcome : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "WelcomeShownAt",
                table: "Merchants",
                type: "datetimeoffset",
                nullable: true);

            // Los vendedores que ya existían no ven la ventana de bienvenida: es solo para los nuevos.
            migrationBuilder.Sql("UPDATE [Merchants] SET [WelcomeShownAt] = [CreatedAt] WHERE [WelcomeShownAt] IS NULL;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "WelcomeShownAt",
                table: "Merchants");
        }
    }
}
